using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Pacer
{
    internal static class AllowanceDialogTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Allowance dialog failed at " + step);
        }

        static void Click(Window dialog, string name)
        {
            ((Button)dialog.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static async Task Open(Controller pacer, int? initial, DateTimeOffset? reset, Func<int?, bool> save,
            Action<Window> inspect)
        {
            var owner = pacer.Window;
            var showing = owner.Dispatcher.InvokeAsync(() =>
                AllowanceDialog.Show(owner, pacer.Appearance, initial, reset, save));
            await Task.Delay(120);
            if (showing.Task.IsCompleted) await showing.Task;
            var dialog = owner.OwnedWindows.Cast<Window>().Single(w => w.IsVisible);
            try { inspect(dialog); }
            finally { if (dialog.IsVisible) dialog.Close(); }
            await showing.Task;
        }

        static void CheckColors(Window dialog, Window owner, string name)
        {
            dialog.UpdateLayout();
            var hour = (TextBox)dialog.FindName("Hour");
            var save = (Button)dialog.FindName("Save");
            var triggers = hour.Template.Triggers.OfType<Trigger>().ToArray();
            Check(triggers.Any(t => t.Property == UIElement.IsMouseOverProperty) &&
                triggers.Any(t => t.Property == UIElement.IsKeyboardFocusedProperty), name + " hover and focus styles");
            var selected = (RadioButton)dialog.FindName(hour.IsEnabled ? "Custom" : "Automatic");
            Check(selected.IsChecked == true && selected.Foreground == owner.FindResource("OnSelected"),
                name + " selected mode");
            Check(dialog.Background == owner.FindResource("Surface") &&
                hour.Background == owner.FindResource("Input") &&
                hour.Foreground == owner.FindResource(hour.IsEnabled ? "InputText" : "Disabled") &&
                save.Background == owner.FindResource("Accent"), name + " live colors");
        }

        internal static async Task Run(Controller pacer, string directory)
        {
            var window = pacer.Window;
            var gear = (Button)window.FindName("AllowanceTime");
            var palette = (Button)window.FindName("OpenThemes");
            var position = gear.TranslatePoint(new Point(gear.ActualWidth, 0), palette);
            Check(gear.IsVisible && gear.RenderSize == palette.RenderSize && Math.Abs(position.X + 6) < 1 &&
                Math.Abs(position.Y) < 1 && AutomationProperties.GetName(gear) == "Set daily allowance time" &&
                gear.ToolTip != null && gear.TabIndex < palette.TabIndex, "gear placement and accessibility");
            var next = (TextBlock)window.FindName("Next");
            string original = next.Text;
            foreach (bool customTime in new[] { true, false })
            {
                var open = window.Dispatcher.InvokeAsync(() => Click(window, "AllowanceTime"));
                await Task.Delay(150);
                if (open.Task.IsCompleted) await open.Task;
                var dialog = window.OwnedWindows.Cast<Window>().Single(w => w.IsVisible);
                try
                {
                    ((RadioButton)dialog.FindName(customTime ? "Custom" : "Automatic")).IsChecked = true;
                    if (customTime)
                    {
                        ((TextBox)dialog.FindName("Hour")).Text = "17";
                        ((TextBox)dialog.FindName("Minute")).Text = "29";
                    }
                    Click(dialog, "Save");
                }
                finally { if (dialog.IsVisible) dialog.Close(); }
                await open.Task;
                var budget = new Budget(directory);
                Check(customTime ? budget.AllowanceTime == 1049 && next.Text.Contains(
                    DateTime.Today.AddMinutes(1049).ToShortTimeString()) : budget.AllowanceTime == null &&
                    next.Text == original, "gear save, redraw and reopen");
            }
            var appearance = pacer.Appearance;
            var reset = new DateTimeOffset(new DateTime(2025, 3, 11, 9, 17, 0, DateTimeKind.Local));
            int attempts = 0;
            int? saved = null;
            Func<int?, bool> save = value => {
                if (++attempts == 1) return false;
                saved = value;
                return true;
            };
            try
            {
                await Open(pacer, null, reset, save, dialog => {
                    var automatic = (RadioButton)dialog.FindName("Automatic");
                    var custom = (RadioButton)dialog.FindName("Custom");
                    var hour = (TextBox)dialog.FindName("Hour");
                    var minute = (TextBox)dialog.FindName("Minute");
                    var notice = (TextBlock)dialog.FindName("Notice");
                    Check(automatic.IsChecked == true && !hour.IsEnabled && !minute.IsEnabled &&
                        hour.Text == "09" && minute.Text == "17", "automatic reset");
                    Check(((Button)dialog.FindName("Save")).IsDefault &&
                        ((Button)dialog.FindName("Cancel")).IsCancel &&
                        AutomationProperties.GetName(hour) == "Hour" &&
                        AutomationProperties.GetName(minute) == "Minute", "keyboard and accessible names");
                    CheckColors(dialog, pacer.Window, "system");
                    foreach (var theme in ThemeCatalog.Load().Themes)
                    {
                        appearance.Select(theme);
                        CheckColors(dialog, pacer.Window, theme.Id);
                        custom.IsChecked = true;
                        CheckColors(dialog, pacer.Window, theme.Id);
                        automatic.IsChecked = true;
                    }
                    appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
                    CheckColors(dialog, pacer.Window, "contrast");
                    var page = (StackPanel)dialog.FindName("Page");
                    Check(page.LayoutTransform.Value.M11 == 1.5, "live text scaling");
                    appearance.Select(null);
                    custom.IsChecked = true;
                    Check(hour.IsEnabled && minute.IsEnabled, "custom fields enabled");
                    hour.Text = "24";
                    Click(dialog, "Save");
                    Check(attempts == 0 && notice.IsVisible, "invalid hour");
                    hour.Text = "00";
                    minute.Text = "60";
                    Click(dialog, "Save");
                    Check(attempts == 0 && notice.IsVisible, "invalid minute");
                    minute.Text = "00";
                    Click(dialog, "HourDown");
                    Click(dialog, "MinuteDown");
                    Check(hour.Text == "23" && minute.Text == "59", "wrap backward");
                    automatic.IsChecked = true;
                    Check(hour.Text == "09" && minute.Text == "17", "preview automatic");
                    custom.IsChecked = true;
                    Check(hour.Text == "23" && minute.Text == "59", "retain edits");
                    Click(dialog, "Save");
                    Check(attempts == 1 && dialog.IsVisible && notice.IsVisible && saved == null, "write failure");
                    Click(dialog, "Save");
                    Check(saved == 1439 && !dialog.IsVisible, "retry");
                });
                await Open(pacer, saved, null, save, dialog => {
                    Check(((RadioButton)dialog.FindName("Custom")).IsChecked == true &&
                        ((TextBox)dialog.FindName("Hour")).Text == "23", "reopen custom");
                    Click(dialog, "MinuteUp");
                    Check(((TextBox)dialog.FindName("Minute")).Text == "00", "wrap forward");
                    Click(dialog, "Cancel");
                    Check(!dialog.IsVisible && saved == 1439 && attempts == 2, "cancel");
                });
                await Open(pacer, saved, null, save, dialog => {
                    ((RadioButton)dialog.FindName("Automatic")).IsChecked = true;
                    Check(((TextBox)dialog.FindName("Hour")).Text == "", "unknown reset");
                    Click(dialog, "Save");
                    Check(!dialog.IsVisible && saved == null && attempts == 3, "restore automatic");
                });
            }
            finally { appearance.Select(null); }
        }
    }
}
