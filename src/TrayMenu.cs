// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MenuOption = System.Windows.Controls.MenuItem;
using Slider = System.Windows.Controls.Slider;
using Window = System.Windows.Window;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace Pacer
{
    // Let Windows Forms handle menu sizing, keyboard navigation and accessibility.
    // Resolve the dashboard's current brushes at paint time, including high contrast.
    internal sealed class TrayMenu : ContextMenuStrip
    {
        public readonly Font DefaultItemFont;
        internal System.Action RefreshMonitors { get; private set; }

        internal static Color Token(Window window, string key)
        {
            var brush = (SolidColorBrush)window.TryFindResource(key);
            return Color.FromArgb(brush.Color.R, brush.Color.G, brush.Color.B);
        }

        public TrayMenu(Window window)
        {
            ShowImageMargin = false;
            ShowCheckMargin = true;
            DefaultItemFont = new Font(Font, FontStyle.Bold);
            Renderer = new ThemeRenderer(window);
        }

        protected override void OnItemClicked(ToolStripItemClickedEventArgs e)
        {
            // DropDown normally closes the whole chain before invoking Click.
            // Only the root's checkable preferences opt out, never Open/Refresh/Quit.
            var option = e.ClickedItem as ToolStripMenuItem;
            if (option == null || !option.CheckOnClick) base.OnItemClicked(e);
        }

        internal void RaiseOpenMenus()
        {
            // A topmost dashboard or card may overlap the settings being adjusted.
            if (!Visible) return;
            WindowPlacement.RaiseWithoutActivation(Handle);
            foreach (ToolStripItem entry in Items)
            {
                var item = entry as ToolStripMenuItem;
                if (item != null && item.HasDropDownItems && item.DropDown.Visible)
                    WindowPlacement.RaiseWithoutActivation(item.DropDown.Handle);
            }
        }

        ToolStripMenuItem Submenu(string name, string text, bool checkMargin = false)
        {
            var item = new ToolStripMenuItem(text) { Name = name };
            var popup = (ToolStripDropDownMenu)item.DropDown;
            popup.ShowImageMargin = false;
            popup.ShowCheckMargin = checkMargin;
            popup.Renderer = Renderer;
            popup.Closing += (sender, e) => {
                if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true;
            };
            Items.Add(item);
            return item;
        }

        internal void AddPosition(System.Windows.Controls.ContextMenu settings, MenuOption gear,
            System.Action<CompactCorner?, string> position)
        {
            var tray = Submenu("WidgetPosition", "Mini/Compact &Position");
            System.Action<string, CompactCorner?, string> add = (label, corner, device) => {
                var item = new MenuOption { Header = label.Replace("_", "__"), StaysOpenOnClick = true };
                item.Click += delegate { position(corner, device); };
                gear.Items.Add(item);
                tray.DropDownItems.Add(label.Replace("&", "&&"), null, delegate {
                    position(corner, device);
                    RaiseOpenMenus();
                });
            };
            add("Top Left", CompactCorner.TopLeft, null);
            add("Top Right", CompactCorner.TopRight, null);
            add("Bottom Left", CompactCorner.BottomLeft, null);
            add("Bottom Right", CompactCorner.BottomRight, null);
            gear.Items.Add(new System.Windows.Controls.Separator());
            tray.DropDownItems.Add(new ToolStripSeparator());
            int fixedItems = gear.Items.Count;
            RefreshMonitors = delegate {
                while (gear.Items.Count > fixedItems) gear.Items.RemoveAt(fixedItems);
                while (tray.DropDownItems.Count > fixedItems) tray.DropDownItems[fixedItems].Dispose();
                var names = WidgetDisplays.FriendlyNames();
                int number = 0;
                foreach (var screen in Screen.AllScreens)
                {
                    string name;
                    names.TryGetValue(screen.DeviceName, out name);
                    add(WidgetDisplays.Label(++number, name), null, screen.DeviceName);
                }
            };
            Opening += delegate { RefreshMonitors(); };
            settings.Opened += delegate { RefreshMonitors(); };
        }

        static void MatchEnabled(ToolStripItem item, System.Windows.UIElement source)
        {
            item.Enabled = source.IsEnabled;
            source.IsEnabledChanged += delegate { item.Enabled = source.IsEnabled; };
        }

        // Let the dashboard's handlers own validation, persistence and live updates.
        static ToolStripMenuItem Toggle(MenuOption source, string text)
        {
            var item = new ToolStripMenuItem(text) {
                Name = source.Name, AccessibleName = text.Replace("&", ""),
                CheckOnClick = true, Checked = source.IsChecked
            };
            source.Checked += delegate { item.Checked = source.IsChecked; };
            source.Unchecked += delegate { item.Checked = source.IsChecked; };
            MatchEnabled(item, source);
            item.Click += delegate {
                source.IsChecked = item.Checked;
                item.Checked = source.IsChecked;
            };
            return item;
        }

        internal void AddSettings(Dashboard view, Budget budget, System.Func<int?, bool> saveTime, System.Action flush)
        {
            Items.Add(Toggle(view.AlwaysOnTop, "&Always on top"));
            var allowance = Submenu("AllowanceTime", "&Daily allowance time…", true);
            TrayAllowanceEditor.Attach(allowance, view, budget, saveTime);
            MatchEnabled(allowance, view.AllowanceTime);
            var forecast = Submenu("ForecastRefresh", "&Forecast refresh", true);
            var choices = (MenuOption)view.Window.FindName("ForecastRefresh");
            MatchEnabled(forecast, choices);
            foreach (MenuOption option in choices.Items)
            {
                var item = Toggle(option, option.Header.ToString().Replace("_", ""));
                forecast.DropDownItems.Add(item);
                var label = "&Forecast refresh (" + item.Text + ")";
                option.Checked += delegate { forecast.Text = label; };
                if (option.IsChecked) forecast.Text = label;
            }
            Items.Add(Toggle(view.LockCompact, "&Lock Mini and Compact"));
            var startup = Toggle(view.Startup, "Start with &Windows");
            Items.Add(startup);
            System.Action updateStartup = delegate {
                startup.Text = view.Startup.IsEnabled ? "Start with &Windows" : "Start with &Windows (Unavailable)";
                startup.ToolTipText = (string)view.Startup.ToolTip;
            };
            Opening += delegate { updateStartup(); };
            startup.Click += delegate { updateStartup(); };
            AddOpacity(view, flush);
        }

        internal void AddWeeklyRange(Dashboard view, WeeklyRingRange range, System.Action redraw)
        {
            var item = Submenu("WeeklyRingSetting", "Weekly Ring Range");
            MatchEnabled(item, (MenuOption)view.Window.FindName("WeeklyRingSetting"));
            WeeklyRingEditor.Attach(view, item, range, redraw);
        }

        void AddOpacity(Dashboard view, System.Action flush)
        {
            var source = (Slider)view.Window.FindName("CompactOpacity");
            var item = Submenu("OpacitySetting", "Mini and Compact opacity");
            MatchEnabled(item, source);
            var slider = new TrackBar {
                AccessibleName = "Mini and Compact opacity (percent)", TickStyle = TickStyle.None,
                Minimum = (int)source.Minimum, Maximum = (int)source.Maximum,
                SmallChange = (int)source.SmallChange, LargeChange = (int)source.LargeChange,
                Value = (int)source.Value, Width = 200
            };
            item.DropDownItems.Add(new ToolStripControlHost(slider) { Name = "CompactOpacity" });
            System.Action sync = delegate {
                slider.Value = (int)System.Math.Round(source.Value);
                item.Text = "Mini and Compact &opacity (" + slider.Value + "%)";
            };
            sync();
            source.ValueChanged += delegate { sync(); };
            slider.ValueChanged += delegate { source.Value = slider.Value; };
            System.Action style = delegate { slider.BackColor = Token(view.Window, "Card"); };
            item.DropDownOpening += delegate { style(); };
            view.Appearance.Changed += delegate { if (item.DropDown.Visible) style(); };
            item.DropDownOpened += delegate { slider.Focus(); };
            item.DropDownClosed += delegate { flush(); };
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && DefaultItemFont != null) DefaultItemFont.Dispose();
        }

        sealed class ThemeRenderer : ToolStripRenderer
        {
            readonly Window window;

            public ThemeRenderer(Window window) { this.window = window; }

            Color Token(string key)
            {
                return TrayMenu.Token(window, key);
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var brush = new SolidBrush(Token("Card")))
                    e.Graphics.FillRectangle(brush, e.ToolStrip.ClientRectangle);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using (var pen = new Pen(Token("ControlBorder")))
                    e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var pen = new Pen(Token("Edge")))
                    e.Graphics.DrawLine(pen, 0, y, e.Item.Width - 1, y);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                bool active = e.Item.Enabled && e.Item.Selected;
                using (var brush = new SolidBrush(Token(active ? "Selected" : "Card")))
                    e.Graphics.FillRectangle(brush, 0, 0, e.Item.Width, e.Item.Height);
                if (active || !e.Item.Enabled)
                {
                    using (var pen = new Pen(Token(active ? "Focus" : "Disabled")))
                    {
                        if (!active) pen.DashStyle = DashStyle.Dash;
                        e.Graphics.DrawRectangle(pen, 0, 0, e.Item.Width - 1, e.Item.Height - 1);
                    }
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                string role = !e.Item.Enabled ? "Disabled" : e.Item.Selected ? "OnSelected" : "Ink";
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, Token(role), e.TextFormat);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = Token(!e.Item.Enabled ? "Disabled" : e.Item.Selected ? "OnSelected" : "Ink");
                base.OnRenderArrow(e);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                var bounds = e.ImageRectangle;
                float unit = System.Math.Min(bounds.Width, bounds.Height) / 16f;
                var state = e.Graphics.Save();
                try
                {
                    e.Graphics.TranslateTransform(bounds.Left, bounds.Top);
                    e.Graphics.ScaleTransform(unit, unit);
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var pen = new Pen(Token(e.Item.Selected ? "OnSelected" : "Ink"), 2))
                        e.Graphics.DrawLines(pen, new[] { new Point(2, 8), new Point(6, 12), new Point(14, 4) });
                }
                finally { e.Graphics.Restore(state); }
            }
        }
    }
}
