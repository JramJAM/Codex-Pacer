// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace Pacer
{
    // The editors own their text drafts. The picker only previews a time and
    // reports explicit selections, in minutes after midnight.
    internal sealed class TimePicker
    {
        internal const string Format = "h:mm tt";
        readonly Window dialog;
        readonly Action<int> pick;
        readonly Button hour, minute, period;
        int minutes;

        internal TimePicker(Window dialog, Action<int> pick)
        {
            this.dialog = dialog;
            this.pick = pick;
            hour = Add("Hour", "Choose an hour from 1 to 12", 12, "Hours",
                n => (n + 1).ToString(CultureInfo.InvariantCulture),
                n => minutes / 720 * 720 + (n + 1) % 12 * 60 + minutes % 60);
            minute = Add("Minute", "Choose a minute from 00 to 59", 60, "Minutes",
                n => n.ToString("00", CultureInfo.InvariantCulture), n => minutes / 60 * 60 + n);
            period = Add("Meridiem", "Choose AM or PM", 2, null,
                n => n == 0 ? "AM" : "PM", n => minutes % 720 + n * 720);
        }

        internal void Show(int? value)
        {
            minutes = value ?? 0;
            SetLabel(hour, (minutes / 60 + 11) % 12, value.HasValue);
            SetLabel(minute, minutes % 60, value.HasValue);
            SetLabel(period, minutes / 720, value.HasValue);
        }

        void SetLabel(Button button, int index, bool known)
        {
            var menu = button.ContextMenu;
            var selected = (MenuItem)menu.Items[index];
            foreach (MenuItem item in menu.Items) item.IsChecked = item == selected && known;
            string label = button == period ? "AM/PM" : button.Name;
            if (known) label = (button == period ? "" : button.Name + "  ") + selected.Header;
            button.Content = label + "   ▾";
            AutomationProperties.SetName(button, label);
        }

        Button Add(string name, string help, int count, string panel, Func<int, string> label, Func<int, int> change)
        {
            var button = new Button { Name = name, Padding = new Thickness(5), Margin = new Thickness(2, 0, 2, 0) };
            AutomationProperties.SetHelpText(button, help);
            ((Panel)dialog.FindName("Clock")).Children.Add(button);
            dialog.RegisterName(name, button);
            var menu = new ContextMenu {
                PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
            };
            button.ContextMenu = menu;
            if (panel != null) menu.ItemsPanel = (ItemsPanelTemplate)dialog.FindResource(panel);
            AutomationProperties.SetName(menu, help);
            menu.Resources.MergedDictionaries.Add(dialog.Resources);
            // Scale the cells so the popup measures the full grid at large text sizes.
            var scale = new Binding("LayoutTransform") { Source = dialog.FindName("Page") };
            for (int n = 0; n < count; n++)
            {
                int number = n;
                var option = new MenuItem {
                    Header = label(number),
                    Style = (Style)dialog.FindResource("TimeOption")
                };
                option.SetBinding(FrameworkElement.LayoutTransformProperty, scale);
                option.Click += delegate {
                    pick(change(number));
                    button.Focus();
                };
                menu.Items.Add(option);
            }
            button.Click += delegate { menu.IsOpen = true; };
            menu.Opened += delegate {
                foreach (MenuItem item in menu.Items)
                    if (item.IsChecked) { item.Focus(); break; }
            };
            return button;
        }
    }
}
