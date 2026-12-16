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
            Window dialog;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AllowanceDialog.xaml"))
                dialog = (Window)XamlReader.Load(stream);
            dialog.Owner = owner;
            dialog.Resources.MergedDictionaries.Add(owner.Resources);
            var page = (StackPanel)dialog.FindName("Page");
            var automatic = (RadioButton)dialog.FindName("Automatic");
            var custom = (RadioButton)dialog.FindName("Custom");
            var hint = (TextBlock)dialog.FindName("Hint");
            var notice = (TextBlock)dialog.FindName("Notice");
            var hour = Field(dialog, "Hour", 24);
            var minute = Field(dialog, "Minute", 60);
            DateTime local = reset.HasValue ? reset.Value.LocalDateTime : DateTime.Now;
            int initial = minutes ?? (local.Hour * 60 + local.Minute);
            string chosenHour = Digits(initial / 60);
            string chosenMinute = Digits(initial % 60);

            automatic.Checked += delegate {
                notice.Visibility = Visibility.Collapsed;
                hour.Text = reset.HasValue ? Digits(local.Hour) : "";
                minute.Text = reset.HasValue ? Digits(local.Minute) : "";
                hint.Text = reset.HasValue ?
                    "Use the weekly reset time each day (" + local.ToShortTimeString() + " local time)." :
                    "Use the weekly reset time once Codex reports it.";
            };
            custom.Unchecked += delegate {
                chosenHour = hour.Text;
                chosenMinute = minute.Text;
            };
            custom.Checked += delegate {
                hour.Text = chosenHour;
                minute.Text = chosenMinute;
                notice.Visibility = Visibility.Collapsed;
                hint.Text = "Use this local time every day. The weekly reset still takes priority if it comes first.";
            };
            var selected = minutes.HasValue ? custom : automatic;
            selected.IsChecked = true;
            dialog.Loaded += delegate { selected.Focus(); };
            ((Button)dialog.FindName("Cancel")).Click += delegate { dialog.DialogResult = false; };
            ((Button)dialog.FindName("Save")).Click += delegate {
                int? value = null;
                if (custom.IsChecked == true)
                {
                    int h, m;
                    if (!Parse(hour, 24, out h))
                    {
                        Error(notice, "Enter an hour from 00 to 23.", hour);
                        return;
                    }
                    if (!Parse(minute, 60, out m))
                    {
                        Error(notice, "Enter a minute from 00 to 59.", minute);
                        return;
                    }
                    value = h * 60 + m;
                }
                if (save(value)) dialog.DialogResult = true;
                else Error(notice, "Could not save the time. Check your settings folder permissions and try again.");
            };

            Action apply = delegate {
                double scale = appearance.StyleDialog(dialog);
                page.LayoutTransform = new ScaleTransform(scale, scale);
                var area = Screen.FromHandle(new WindowInteropHelper(owner).Handle).WorkingArea;
                var dpi = VisualTreeHelper.GetDpi(owner);
                dialog.MaxWidth = area.Width / dpi.DpiScaleX;
                dialog.MaxHeight = area.Height / dpi.DpiScaleY;
            };
            DependencyPropertyChangedEventHandler hide = delegate { if (!owner.IsVisible) dialog.Close(); };
            apply();
            dialog.SourceInitialized += delegate { apply(); };
            appearance.Changed += apply;
            owner.IsVisibleChanged += hide;
            try { dialog.ShowDialog(); }
            finally
            {
                owner.IsVisibleChanged -= hide;
                appearance.Changed -= apply;
            }
        }

        static string Digits(int value) { return value.ToString("00", CultureInfo.InvariantCulture); }

        static bool Parse(TextBox field, int limit, out int value)
        {
            return int.TryParse(field.Text, NumberStyles.None, CultureInfo.InvariantCulture, out value) &&
                field.Text.Length <= 2 && value >= 0 && value < limit;
        }

        static TextBox Field(Window dialog, string name, int limit)
        {
            var field = (TextBox)dialog.FindName(name);
            Action<int> step = delta => {
                int value;
                if (!Parse(field, limit, out value)) value = 0;
                field.Text = Digits((value + delta + limit) % limit);
                field.SelectAll();
            };
            ((Button)dialog.FindName(name + "Up")).Click += delegate { step(1); };
            ((Button)dialog.FindName(name + "Down")).Click += delegate { step(-1); };
            field.GotKeyboardFocus += delegate { field.SelectAll(); };
            field.PreviewKeyDown += (sender, e) => {
                if (e.Key != Key.Up && e.Key != Key.Down) return;
                step(e.Key == Key.Up ? 1 : -1);
                e.Handled = true;
            };
            return field;
        }

        static void Error(TextBlock notice, string message, TextBox field = null)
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
