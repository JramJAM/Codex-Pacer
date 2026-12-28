// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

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
            var button = (Button)dialog.FindName(name);
            if (button.Command == null) button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else
            {
                Check(button.IsEnabled, "available save command");
                ((RoutedCommand)button.Command).Execute(null, button);
            }
        }

        static void Submit(TextBox time, string text)
        {
            time.Text = text;
            var enter = time.InputBindings.OfType<KeyBinding>().Single(binding =>
                binding.Key == Key.Enter && binding.Modifiers == ModifierKeys.None);
            var command = (RoutedCommand)enter.Command;
            Check(command.CanExecute(null, time), "Enter can submit");
            command.Execute(null, time);
        }

        static async Task WaitForSave(Window dialog)
        {
            // WPF evaluates routed commands at idle, sometimes after the dialog becomes visible.
            var save = (Button)dialog.FindName("Save");
            for (int i = 0; !save.IsEnabled && i < 40; ++i) await Task.Delay(25);
            Check(save.IsEnabled, "initial save command");
        }

        static async Task<Window> WaitForDialog(Window owner, Task opening)
        {
            for (int i = 0; i < 100; ++i)
            {
                await Task.Delay(30);
                // MenuItem may finish handling Enter before WPF dispatches Click.
                if (opening.IsCompleted) await opening;
                var dialog = owner.OwnedWindows.Cast<Window>().SingleOrDefault(w => w.IsVisible && w.IsActive);
                if (dialog != null) return dialog;
            }
            throw new Exception("Expected an active allowance dialog.");
        }

        static async Task Open(Controller pacer, int? initial, DateTimeOffset? reset, Func<int?, bool> save,
            Action<Window> inspect)
        {
            var owner = pacer.Window;
            var showing = owner.Dispatcher.InvokeAsync(() =>
                AllowanceDialog.Show(owner, pacer.Appearance, initial, reset, save));
            var dialog = await WaitForDialog(owner, showing.Task);
            try { await WaitForSave(dialog); inspect(dialog); }
            finally { if (dialog.IsVisible) dialog.Close(); }
            await showing.Task;
        }

        static void CheckColors(Window dialog, Window owner, string name)
        {
            dialog.UpdateLayout();
            var time = (TextBox)dialog.FindName("Time");
            var save = (Button)dialog.FindName("Save");
            var triggers = time.Template.Triggers.OfType<Trigger>().ToArray();
            Check(triggers.Any(t => t.Property == UIElement.IsMouseOverProperty) &&
                triggers.Any(t => t.Property == UIElement.IsKeyboardFocusedProperty), name + " hover and focus styles");
            var selected = (RadioButton)dialog.FindName(time.IsEnabled ? "Custom" : "Automatic");
            Check(selected.IsChecked == true && selected.Foreground == owner.FindResource("OnSelected"),
                name + " selected mode");
            Check(dialog.Background == owner.FindResource("Surface") &&
                time.Background == owner.FindResource("Input") &&
                time.Foreground == owner.FindResource(time.IsEnabled ? "InputText" : "Disabled") &&
                save.Background == owner.FindResource("Accent"), name + " live colors");
        }

        static RadioButton Day(UniformGrid grid, DateTime target)
        {
            return grid.Children.Cast<RadioButton>().Single(b => target.Equals(b.Tag));
        }

        static DateTime? Selection(UniformGrid grid)
        {
            return grid.Children.Cast<RadioButton>().Where(b => b.IsChecked == true)
                .Select(b => (DateTime?)b.Tag).SingleOrDefault();
        }

        static void CheckDays(UniformGrid grid, DateTime today)
        {
            Check(grid.IsVisible && grid.Children.Count == 8, "today through next week only");
            for (int i = 0; i <= 7; ++i)
            {
                var date = today.AddDays(i);
                var button = (RadioButton)grid.Children[i];
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                var title = i == 0 ? "Today" : date.ToString("ddd", culture);
                Check(date.Equals(button.Tag) && button.IsVisible && button.Focusable && button.IsEnabled &&
                    (string)button.Content == title + "\n" + date.ToString("MMM d", culture) &&
                    AutomationProperties.GetName(button).Contains(date.ToString("dddd, MMMM d, yyyy", culture)),
                    "visible and accessible date " + i);
            }
        }

        static void Pick(UniformGrid grid, DateTime target)
        {
            var button = Day(grid, target);
            Check(button.Focus() && button.IsHitTestVisible, "available day");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Selection(grid) == target, "choose date in grid");
        }

        static async Task CheckReset(Controller pacer)
        {
            var owner = pacer.Window;
            var calendar = (TextBlock)owner.FindName("ResetCalendar");
            var menu = calendar.ContextMenu;
            var item = menu.Items.Cast<MenuItem>().Single();
            Check(calendar.IsVisible && calendar.Focusable && menu.PlacementTarget == calendar &&
                (string)item.Header == "Set One-Time Reset", "calendar-only reset menu");
            var reset = (TextBlock)owner.FindName("Reset");
            var normal = reset.Text;
            var later = DateTime.Today.AddDays(7);
            var earlier = DateTime.Today.AddDays(2);
            DateTime? saved = null;
            var savedTime = "9:17 AM";
            foreach (string step in new[] { "save", "cancel", "outside", "edit outside", "replace", "shortcut", "clear" })
            {
                var showing = owner.Dispatcher.InvokeAsync(() => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
                var dialog = await WaitForDialog(owner, showing.Task);
                try
                {
                    await WaitForSave(dialog);
                    var date = (UniformGrid)dialog.FindName("Date");
                    var day = (TextBox)dialog.FindName("DateText");
                    var time = (TextBox)dialog.FindName("Time");
                    var notice = (TextBlock)dialog.FindName("Notice");
                    CheckDays(date, DateTime.Today);
                    Check(((Button)dialog.FindName("Clear")).IsVisible == (saved != null) &&
                        (saved == null || Selection(date) == (saved > later ? null : saved) &&
                        time.Text == savedTime &&
                        day.Text == saved.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)),
                        "reset reopens " + step);
                    if (step == "save")
                    {
                        foreach (var start in new[] { new DateTime(2026, 12, 28), new DateTime(2028, 2, 26),
                            new DateTime(2026, 3, 6), new DateTime(2026, 10, 30) })
                        {
                            ResetDialog.ShowDays(date, start, start.AddDays(8));
                            CheckDays(date, start);
                            Check(Selection(date) == null, "outside date unselected");
                            ResetDialog.ShowDays(date, start.AddDays(1), start.AddDays(8));
                            CheckDays(date, start.AddDays(1));
                            Check(Selection(date) == start.AddDays(8), "date becomes visible after midnight");
                        }
                        ResetDialog.ShowDays(date, DateTime.Today, later);
                        var first = Day(date, DateTime.Today);
                        Check(first.Focus(), "focus first day");
                        DashboardMouseTests.PrimeMouse(first);
                        foreach (var keyEvent in new[] { Keyboard.KeyDownEvent, Keyboard.KeyUpEvent })
                            first.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(first),
                                Environment.TickCount, Key.Space) { RoutedEvent = keyEvent });
                        Check(Selection(date) == DateTime.Today, "Space selects today");
                        Submit(time, "00:00");
                        Check(dialog.IsVisible && notice.IsVisible && reset.Text == normal, "past reset rejected");
                        Pick(date, later);
                        Check(!notice.IsVisible && time.Text == "12:00 AM", "selecting a date preserves the time");
                        await PickTime(dialog, "Meridiem", 1);
                        Check(time.Text == "12:00 PM", "noon");
                        await PickTime(dialog, "Hour", 9);
                        await PickTime(dialog, "Minute", 17);
                        Check(time.Text == "9:17 PM", "hour preserves PM");
                        await PickTime(dialog, "Meridiem", 0);
                        Check(time.Text == "9:17 AM", "select time with no typing");
                        Checks.Capture(dialog, "reset-system");
                        pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
                        dialog.UpdateLayout();
                        var inactive = Day(date, earlier);
                        inactive.IsEnabled = false;
                        dialog.UpdateLayout();
                        var label = (TextBlock)inactive.Template.FindName("Label", inactive);
                        Check(label.Foreground == owner.FindResource("Disabled") &&
                            inactive.Template.Triggers.OfType<Trigger>().Any(t => t.Property == UIElement.IsMouseOverProperty),
                            "disabled and hover styles");
                        Check(Day(date, later).Focus(), "focus selected day at large text");
                        dialog.UpdateLayout();
                        foreach (RadioButton button in date.Children)
                        {
                            var text = (TextBlock)button.Template.FindName("Label", button);
                            Check(text.ActualWidth <= button.ActualWidth && text.ActualHeight <= button.ActualHeight,
                                "day labels fit at large text");
                        }
                        Checks.Capture(dialog, "reset-contrast");
                        inactive.IsEnabled = true;
                        var minutes = ((Button)dialog.FindName("Minute")).ContextMenu;
                        Check(((MenuItem)minutes.Items[59]).LayoutTransform.Value.M11 == 1.5,
                            "picker follows text scaling");
                        await PickTime(dialog, "Minute", 17);
                        foreach (var theme in pacer.Appearance.Catalog.Themes)
                        {
                            pacer.Appearance.Select(theme);
                            dialog.UpdateLayout();
                            Check(Day(date, later).Background == owner.FindResource("Selected") &&
                                Day(date, later).Foreground == owner.FindResource("OnSelected") &&
                                time.Foreground == owner.FindResource("InputText"), "reset theme " + theme.Id);
                            Checks.Capture(dialog, "reset-" + theme.Id);
                        }
                        pacer.Appearance.Select(null);
                        saved = later;
                        Click(dialog, "Save");
                    }
                    else if (step == "cancel")
                    {
                        foreach (var field in new[] { day, time })
                        {
                            var other = field == time ? day : time;
                            field.Focus();
                            foreach (var example in new System.Collections.Generic.Dictionary<string, string> {
                                { "9am", "9:00 AM" }, { "245pm", "2:45 PM" },
                                { "09:00", "9:00 AM" }, { "14:45", "2:45 PM" },
                                { "00:00", "12:00 AM" }, { "12:00", "12:00 PM" }
                            })
                            {
                                field.Text = example.Key;
                                other.Focus();
                                Check(time.Text == example.Value && Selection(date) == later, example.Key + " from " + field.Name);
                                field.Focus();
                            }
                            field.Text = "4pm";
                            other.Focus();
                            Check(time.Text == "4:00 PM" && Selection(date) == later, "4pm from " + field.Name);
                            field.Focus();
                            field.Text = "915am";
                            other.Focus();
                            Check(time.Text == "9:15 AM" && Selection(date) == later, "915am from " + field.Name);
                        }
                        day.Focus();
                        day.Text = "2027";
                        time.Focus();
                        Check(day.Text == "2027" && time.Text == "9:15 AM", "unfinished year leaves the time alone");
                        day.Focus();
                        day.Text = "tomorrow 4pm";
                        time.Focus();
                        Check(Selection(date) == DateTime.Today.AddDays(1) && time.Text == "4:00 PM", "combined edit");
                        time.Text = "9:";
                        day.Focus();
                        day.Text = "next Friday";
                        time.Focus();
                        Check(time.Text == "9:" && Selection(date).Value.DayOfWeek == DayOfWeek.Friday,
                            "partial time survives a date edit");
                        Submit(time, "25:00");
                        Check(dialog.IsVisible && notice.IsVisible, "bad reset rejected");
                        Submit(day, "02/03/2099");
                        Check(dialog.IsVisible && notice.IsVisible && day.Text == "02/03/2099", "ambiguous date retained");
                        Pick(date, earlier);
                        Click(dialog, "Cancel");
                    }
                    else if (step == "outside")
                    {
                        saved = DateTime.Today.AddDays(8);
                        Submit(day, saved.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
                    }
                    else if (step == "edit outside")
                    {
                        var original = day.Text;
                        time.Focus();
                        time.Text = "9:";
                        ResetDialog.ShowDays(date, DateTime.Today.AddDays(-1), saved.Value);
                        for (int i = 0; i < 30 && !DateTime.Today.Equals(date.Tag); i++) await Task.Delay(100);
                        CheckDays(date, DateTime.Today);
                        Check(Selection(date) == null && day.Text == original && time.Text == "9:",
                            "midnight preserves later date and pending time");
                        savedTime = "2:45 PM";
                        Submit(time, "245pm");
                    }
                    else if (step == "replace")
                    {
                        saved = earlier;
                        Pick(date, earlier);
                        savedTime = "4:00 PM";
                        Submit(day, "4pm");
                    }
                    else if (step == "shortcut")
                    {
                        saved = DateTime.Today.AddDays(1);
                        savedTime = "9:15 AM";
                        Submit(time, "tomorrow 915am");
                    }
                    else
                    {
                        saved = null;
                        Click(dialog, "Clear");
                    }
                    Check(!dialog.IsVisible, "reset closes on " + step);
                }
                finally { if (dialog.IsVisible) dialog.Close(); }
                await showing.Task;
                Check((reset.Text == normal) == (saved == null), "reset redraw " + step);
            }
        }

        static async Task PickTime(Window dialog, string name, int number)
        {
            var button = (Button)dialog.FindName(name);
            var menu = button.ContextMenu;
            button.Focus();
            KeyboardFocusChangedEventHandler prime = delegate { DashboardMouseTests.PrimeMouse(menu); };
            menu.PreviewGotKeyboardFocus += prime;
            try { Click(dialog, name); }
            finally { menu.PreviewGotKeyboardFocus -= prime; }
            await Task.Delay(160);
            if (menu.IsVisible) Checks.Capture(menu, (dialog.FindName("Date") == null ? "daily-time-" : "reset-") + name);
            Check(menu.IsOpen && menu.Items.Count == (name == "Hour" ? 12 : name == "Minute" ? 60 : 2) &&
                menu.Items.Cast<MenuItem>().Single(option => option.IsChecked).IsKeyboardFocused,
                "accessible " + name + " grid, open " + menu.IsOpen + ", focus " + Keyboard.FocusedElement);
            var item = (MenuItem)menu.Items[name == "Hour" ? number - 1 : number];
            var last = (MenuItem)menu.Items[menu.Items.Count - 1];
            var end = last.TranslatePoint(new Point(last.ActualWidth, last.ActualHeight), menu);
            Check(last.IsVisible && end.X <= menu.ActualWidth + 1 && end.Y <= menu.ActualHeight + 1,
                "last " + name + " fits the popup");
            Check(item.IsVisible && item.Focus(), "focus " + name);
            SettingsTests.Enter(item);
            await Task.Delay(160);
            Check(!menu.IsOpen, "close " + name + " picker");
        }

        internal static async Task Run(Controller pacer, string directory)
        {
            var window = pacer.Window;
            await CheckReset(pacer);
            var gear = (Button)window.FindName("Settings");
            var palette = (Button)window.FindName("OpenThemes");
            var position = gear.TranslatePoint(new Point(gear.ActualWidth, 0), palette);
            Check(gear.IsVisible && gear.RenderSize == palette.RenderSize && Math.Abs(position.X + 6) < 1 &&
                Math.Abs(position.Y) < 1 && AutomationProperties.GetName(gear) == "Settings" &&
                gear.ToolTip != null && gear.TabIndex < palette.TabIndex, "gear placement and accessibility");
            var next = (TextBlock)window.FindName("Next");
            string original = next.Text;
            foreach (var bad in new[] { "", " ", "24", "2400", "1260", "9:5", "09:", ":30", "12345",
                "123:45", "14::30", "-1", "+1", "13pm", "0am", "1260pm", "1 02", "1.5", "today", "tomorrow 4pm", "2030-06-02" })
                Check(!AllowanceDialog.Parse(bad).HasValue, "invalid time " + bad);
            var examples = new System.Collections.Generic.Dictionary<string, int> {
                { "2", 120 }, { "1430", 870 }, { "07", 420 }, { "930", 570 },
                { "9:30", 570 }, { "00:00", 0 }, { " 23:59 ", 1439 },
                { "9am", 540 }, { "245pm", 885 }, { "915am", 555 }, { "4pm", 960 },
                { "09:00", 540 }, { "14:45", 885 }, { "12am", 0 }, { "12 PM", 720 }
            };
            foreach (var example in examples)
                Check(AllowanceDialog.Parse(example.Key) == example.Value, "parse " + example.Key);
            for (int minute = 0; minute < 1440; ++minute)
                Check(AllowanceDialog.Parse(AllowanceDialog.Format(minute)) == minute, "daily time round trip");
            await SettingsTests.ToggleTopmost(window, true);
            foreach (string input in new[] { "2", "1430", "245pm", "pick", null })
            {
                await SettingsTests.Open(window);
                var open = window.Dispatcher.InvokeAsync(() => SettingsTests.Enter((MenuItem)window.FindName("AllowanceTime")));
                var dialog = await WaitForDialog(window, open.Task);
                try
                {
                    await WaitForSave(dialog);
                    Check(dialog.IsActive, "allowance editor active above pinned dashboard");
                    var field = (TextBox)dialog.FindName("Time");
                    if (input != null)
                    {
                        ((RadioButton)dialog.FindName("Custom")).IsChecked = true;
                        Check(field.SelectedText == field.Text && (field.Text.EndsWith(" AM") || field.Text.EndsWith(" PM")), "replace on focus");
                        if (input == "1430")
                        {
                            Check(field.Text == "2:00 AM", "normalized hour");
                            Submit(field, "24:30");
                            Check(dialog.IsVisible && new Budget(directory).AllowanceTime == 120, "invalid keeps time");
                        }
                        if (input == "pick")
                        {
                            Check(field.Text == "2:45 PM", "reopen compact PM input");
                            var hour = (Button)dialog.FindName("Hour");
                            foreach (var sample in examples)
                            {
                                field.Focus();
                                field.Text = sample.Key;
                                Check(field.Text == sample.Key, "no rewriting while typing");
                                hour.Focus();
                                Check(field.Text == AllowanceDialog.Format(sample.Value), "normalize " + sample.Key);
                            }
                            field.Focus();
                            field.Text = "9:";
                            hour.Focus();
                            Check(field.Text == "9:", "unfinished input stays editable");
                            await PickTime(dialog, "Hour", 12);
                            await PickTime(dialog, "Minute", 0);
                            await PickTime(dialog, "Meridiem", 1);
                            Check(field.Text == "12:00 PM", "daily noon");
                            await PickTime(dialog, "Meridiem", 0);
                            Check(field.Text == "12:00 AM", "daily midnight");
                            await PickTime(dialog, "Hour", 9);
                            await PickTime(dialog, "Minute", 17);
                            Check(field.Text == "9:17 AM", "daily picker minutes");
                            Checks.Capture(dialog, "daily-time-system");
                            Click(dialog, "Save");
                        }
                        else Submit(field, input);
                    }
                    else
                    {
                        Check(field.Text == "9:17 AM", "reopen picker selection");
                        ((RadioButton)dialog.FindName("Automatic")).IsChecked = true;
                        Click(dialog, "Save");
                    }
                }
                finally { if (dialog.IsVisible) dialog.Close(); }
                await open.Task;
                await Task.Delay(200);
                Check(!gear.ContextMenu.IsOpen && gear.IsKeyboardFocused, "return to Settings");
                var budget = new Budget(directory);
                int expected = input == "pick" ? 557 : input == null ? 0 : examples[input];
                Check(input != null ? budget.AllowanceTime == expected && next.Text.Contains(
                    DateTime.Today.AddMinutes(expected).ToShortTimeString()) : budget.AllowanceTime == null &&
                    next.Text == original, "gear save, redraw and reopen");
            }
            await SettingsTests.ToggleTopmost(window, false);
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
                    var time = (TextBox)dialog.FindName("Time");
                    var notice = (TextBlock)dialog.FindName("Notice");
                    Check(automatic.IsChecked == true && !time.IsEnabled &&
                        time.Text == "9:17 AM", "automatic reset");
                    var controls = (Panel)dialog.FindName("Clock");
                    Check(controls.Children.Cast<Button>().All(b => !b.IsEnabled), "disabled automatic pickers");
                    Check(((Button)dialog.FindName("Save")).IsDefault &&
                        ((Button)dialog.FindName("Cancel")).IsCancel &&
                        AutomationProperties.GetName(time) == "Local time", "keyboard and accessible names");
                    CheckColors(dialog, pacer.Window, "system");
                    foreach (var theme in pacer.Appearance.Catalog.Themes)
                    {
                        appearance.Select(theme);
                        CheckColors(dialog, pacer.Window, theme.Id);
                        custom.IsChecked = true;
                        CheckColors(dialog, pacer.Window, theme.Id);
                        Check(controls.Children.Cast<Button>().All(b => b.IsEnabled && b.Focusable &&
                            AutomationProperties.GetName(b).Length > 0), "accessible custom pickers");
                        Checks.Capture(dialog, "daily-time-" + theme.Id);
                        automatic.IsChecked = true;
                    }
                    appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
                    CheckColors(dialog, pacer.Window, "contrast");
                    var page = (StackPanel)dialog.FindName("Page");
                    Check(page.LayoutTransform.Value.M11 == 1.5, "live text scaling");
                    Checks.Capture(dialog, "daily-time-contrast");
                    appearance.Select(null);
                    custom.IsChecked = true;
                    Check(time.IsEnabled, "custom field enabled");
                    Submit(time, "24");
                    Check(attempts == 0 && notice.IsVisible, "invalid hour");
                    time.Text = "00:60";
                    Click(dialog, "Save");
                    Check(attempts == 0 && notice.IsVisible && time.SelectedText == time.Text, "invalid minute");
                    time.Text = "2359";
                    automatic.IsChecked = true;
                    Check(time.Text == "9:17 AM", "preview automatic");
                    custom.IsChecked = true;
                    Check(time.Text == "2359", "retain edits");
                    Click(dialog, "Save");
                    Check(attempts == 1 && dialog.IsVisible && notice.IsVisible && saved == null, "write failure");
                    Click(dialog, "Save");
                    Check(saved == 1439 && !dialog.IsVisible, "retry");
                });
                await Open(pacer, saved, null, save, dialog => {
                    Check(((RadioButton)dialog.FindName("Custom")).IsChecked == true &&
                        ((TextBox)dialog.FindName("Time")).Text == "11:59 PM", "reopen custom");
                    ((TextBox)dialog.FindName("Time")).Text = "0";
                    Click(dialog, "Cancel");
                    Check(!dialog.IsVisible && saved == 1439 && attempts == 2, "cancel");
                });
                await Open(pacer, saved, null, save, dialog => {
                    ((RadioButton)dialog.FindName("Automatic")).IsChecked = true;
                    Check(((TextBox)dialog.FindName("Time")).Text == "", "unknown reset");
                    Click(dialog, "Save");
                    Check(!dialog.IsVisible && saved == null && attempts == 3, "restore automatic");
                });
            }
            finally { appearance.Select(null); }
        }
    }
}
