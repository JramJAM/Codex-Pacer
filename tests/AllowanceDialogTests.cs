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

        static async Task Open(Controller pacer, int? initial, DateTimeOffset? reset, Func<int?, bool> save,
            Action<Window> inspect)
        {
            var owner = pacer.Window;
            var showing = owner.Dispatcher.InvokeAsync(() =>
                AllowanceDialog.Show(owner, pacer.Appearance, initial, reset, save));
            await Task.Delay(120);
            if (showing.Task.IsCompleted) await showing.Task;
            var dialog = owner.OwnedWindows.Cast<Window>().Single(w => w.IsVisible);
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

        static CalendarDayButton Day(Calendar calendar, DateTime target)
        {
            var item = (CalendarItem)calendar.Template.FindName("PART_CalendarItem", calendar);
            var grid = (Grid)item.Template.FindName("PART_MonthView", item);
            return grid.Children.OfType<CalendarDayButton>().Single(b => target.Equals(b.DataContext));
        }

        static void Pick(Calendar calendar, DateTime target)
        {
            var item = (CalendarItem)calendar.Template.FindName("PART_CalendarItem", calendar);
            for (int i = 0; i < 3 && (calendar.DisplayDate.Year != target.Year ||
                calendar.DisplayDate.Month != target.Month); i++)
            {
                string name = calendar.DisplayDate < target ? "PART_NextButton" : "PART_PreviousButton";
                var arrow = (Button)item.Template.FindName(name, item);
                Check(arrow.IsVisible && arrow.IsEnabled, "calendar navigation");
                arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                calendar.UpdateLayout();
            }
            var day = Day(calendar, target);
            Check(day.IsVisible && !day.IsInactive && !day.IsBlackedOut && day.IsHitTestVisible, "available day");
            day.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(calendar.SelectedDate == target && day.IsSelected, "choose date in calendar grid");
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
            var later = DateTime.Today.AddDays(40);
            var earlier = DateTime.Today.AddDays(2);
            DateTime? saved = null;
            var savedTime = "9:17 AM";
            foreach (string step in new[] { "save", "cancel", "replace", "shortcut", "clear" })
            {
                var showing = owner.Dispatcher.InvokeAsync(() => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
                await Task.Delay(120);
                if (showing.Task.IsCompleted) await showing.Task;
                var dialog = owner.OwnedWindows.Cast<Window>().Single(w => w.IsVisible);
                try
                {
                    await WaitForSave(dialog);
                    var date = (Calendar)dialog.FindName("Date");
                    var day = (TextBox)dialog.FindName("DateText");
                    var time = (TextBox)dialog.FindName("Time");
                    var notice = (TextBlock)dialog.FindName("Notice");
                    Check(((Button)dialog.FindName("Clear")).IsVisible == (saved != null) &&
                        date.IsVisible && date.BlackoutDates.Contains(DateTime.Today.AddDays(-1)) &&
                        (saved == null || date.SelectedDate == saved && Day(date, saved.Value).IsSelected &&
                        !Day(date, saved.Value).IsInactive && time.Text == savedTime &&
                        day.Text == saved.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)),
                        "reset reopens " + step);
                    if (step == "save")
                    {
                        var panel = (CalendarItem)date.Template.FindName("PART_CalendarItem", date);
                        var header = (Button)panel.Template.FindName("PART_HeaderButton", panel);
                        var periods = (Grid)panel.Template.FindName("PART_YearView", panel);
                        header.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        dialog.UpdateLayout();
                        Check(date.DisplayMode == CalendarMode.Year && periods.IsVisible, "choose a month");
                        var month = periods.Children.OfType<CalendarButton>().Single(b => b.HasSelectedDays);
                        month.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Check(date.DisplayMode == CalendarMode.Month, "return to days");
                        Pick(date, DateTime.Today);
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
                                Check(time.Text == example.Value && date.SelectedDate == later, example.Key + " from " + field.Name);
                                field.Focus();
                            }
                            field.Text = "4pm";
                            other.Focus();
                            Check(time.Text == "4:00 PM" && date.SelectedDate == later, "4pm from " + field.Name);
                            field.Focus();
                            field.Text = "915am";
                            other.Focus();
                            Check(time.Text == "9:15 AM" && date.SelectedDate == later, "915am from " + field.Name);
                        }
                        day.Focus();
                        day.Text = "2027";
                        time.Focus();
                        Check(day.Text == "2027" && time.Text == "9:15 AM", "unfinished year leaves the time alone");
                        day.Focus();
                        day.Text = "tomorrow 4pm";
                        time.Focus();
                        Check(date.SelectedDate == DateTime.Today.AddDays(1) && time.Text == "4:00 PM", "combined edit");
                        time.Text = "9:";
                        day.Focus();
                        day.Text = "next Friday";
                        time.Focus();
                        Check(time.Text == "9:" && date.SelectedDate.Value.DayOfWeek == DayOfWeek.Friday,
                            "partial time survives a date edit");
                        Submit(time, "25:00");
                        Check(dialog.IsVisible && notice.IsVisible, "bad reset rejected");
                        Submit(day, "02/03/2099");
                        Check(dialog.IsVisible && notice.IsVisible && day.Text == "02/03/2099", "ambiguous date retained");
                        Pick(date, earlier);
                        Click(dialog, "Cancel");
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
            if (menu.IsVisible) Checks.Capture(menu, "reset-" + name);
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
                "123:45", "14::30", "-1", "+1", "2pm", "1 02", "1.5" })
                Check(!AllowanceDialog.Parse(bad).HasValue, "invalid time " + bad);
            var examples = new System.Collections.Generic.Dictionary<string, int> {
                { "2", 120 }, { "1430", 870 }, { "07", 420 }, { "930", 570 },
                { "9:30", 570 }, { "00:00", 0 }, { " 23:59 ", 1439 }
            };
            foreach (var example in examples)
                Check(AllowanceDialog.Parse(example.Key) == example.Value, "parse " + example.Key);
            await SettingsTests.ToggleTopmost(window, true);
            foreach (string input in new[] { "2", "1430", null })
            {
                await SettingsTests.Open(window);
                var open = window.Dispatcher.InvokeAsync(() => SettingsTests.Enter((MenuItem)window.FindName("AllowanceTime")));
                await Task.Delay(150);
                if (open.Task.IsCompleted) await open.Task;
                var dialog = window.OwnedWindows.Cast<Window>().Single(w => w.IsVisible);
                try
                {
                    await WaitForSave(dialog);
                    Check(dialog.IsActive, "allowance editor active above pinned dashboard");
                    var field = (TextBox)dialog.FindName("Time");
                    if (input != null)
                    {
                        ((RadioButton)dialog.FindName("Custom")).IsChecked = true;
                        Check(field.SelectedText == field.Text && field.Text.Length == 5, "replace on focus");
                        if (input == "1430")
                        {
                            Check(field.Text == "02:00", "normalized hour");
                            Submit(field, "24:30");
                            Check(dialog.IsVisible && new Budget(directory).AllowanceTime == 120, "invalid keeps time");
                        }
                        Submit(field, input);
                    }
                    else
                    {
                        Check(field.Text == "14:30", "normalized minutes");
                        ((RadioButton)dialog.FindName("Automatic")).IsChecked = true;
                        Click(dialog, "Save");
                    }
                }
                finally { if (dialog.IsVisible) dialog.Close(); }
                await open.Task;
                await Task.Delay(200);
                Check(!gear.ContextMenu.IsOpen && gear.IsKeyboardFocused, "return to Settings");
                var budget = new Budget(directory);
                int expected = input == "2" ? 120 : 870;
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
                        time.Text == "09:17", "automatic reset");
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
                        automatic.IsChecked = true;
                    }
                    appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
                    CheckColors(dialog, pacer.Window, "contrast");
                    var page = (StackPanel)dialog.FindName("Page");
                    Check(page.LayoutTransform.Value.M11 == 1.5, "live text scaling");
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
                    Check(time.Text == "09:17", "preview automatic");
                    custom.IsChecked = true;
                    Check(time.Text == "2359", "retain edits");
                    Click(dialog, "Save");
                    Check(attempts == 1 && dialog.IsVisible && notice.IsVisible && saved == null, "write failure");
                    Click(dialog, "Save");
                    Check(saved == 1439 && !dialog.IsVisible, "retry");
                });
                await Open(pacer, saved, null, save, dialog => {
                    Check(((RadioButton)dialog.FindName("Custom")).IsChecked == true &&
                        ((TextBox)dialog.FindName("Time")).Text == "23:59", "reopen custom");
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
