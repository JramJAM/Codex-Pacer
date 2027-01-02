// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Pacer
{
    internal sealed class Dashboard
    {
        internal static readonly TimeSpan MaxAge = PacingDisplay.MaxAge;
        public readonly Window Window;
        public event Action EditReset;
        internal event Action<System.Drawing.Rectangle> CenterWidget;
        readonly ContextMenu miniMenu, compactMenu;
        internal string TrayLabel { get; private set; }
        public Button SwitchPacing { get { return Get<Button>("SwitchPacing"); } }
        public Button ReturnDashboard { get { return Get<Button>("ReturnDashboard"); } }
        public ToggleButton Rollover { get { return Get<ToggleButton>("Rollover"); } }
        public Button MiniMode { get { return Get<Button>("MiniMode"); } }
        public Button CompactMode { get { return Get<Button>("CompactMode"); } }
        public Button Refresh { get { return Get<Button>("Refresh"); } }
        public Button Settings { get { return Get<Button>("Settings"); } }
        public MenuItem Startup { get { return Get<MenuItem>("Startup"); } }
        public MenuItem AlwaysOnTop { get { return Get<MenuItem>("AlwaysOnTop"); } }
        public MenuItem LockCompact { get { return Get<MenuItem>("LockCompact"); } }
        public MenuItem AllowanceTime { get { return Get<MenuItem>("AllowanceTime"); } }

        public RadioButton DailyMode { get { return Get<RadioButton>("DailyMode"); } }
        public RadioButton WeeklyMode { get { return Get<RadioButton>("WeeklyMode"); } }
        ModeChoice mode;

        public void SetMode(ModeChoice mode)
        {
            this.mode = mode;
            bool weekly = mode.Weekly;
            (weekly ? WeeklyMode : DailyMode).IsChecked = true;
            Text("Heading", PacingDisplay.Heading(weekly));
            string action = weekly ? "Switch to Daily Allowance" : "Switch to Weekly Pace";
            System.Windows.Automation.AutomationProperties.SetName(SwitchPacing, action);
            SwitchPacing.ToolTip = action;
            Text("NextLabel", PacingDisplay.NextLabel(weekly));
            Get<Border>("Marker").ToolTip = weekly ? "Balance for a pace of zero" : "Daily stop point";
        }

        public void ShowRollover(bool enabled)
        {
            bool available = shown.CanRollover && !Layout.IsCompact;
            bool active = available && enabled;
            Rollover.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            Rollover.IsChecked = active;
            Rollover.ToolTip = "Rollover Mode (" + (active ? "On" : "Off") + ")\n" +
                System.Windows.Automation.AutomationProperties.GetHelpText(Rollover);
        }

        public void ShowAlwaysOnTop(bool enabled)
        {
            AlwaysOnTop.Header = "_Always on top (" + (enabled ? "On" : "Off") + ")";
            AlwaysOnTop.IsChecked = enabled;
        }

        public void ShowCompactLock(bool locked)
        {
            LockCompact.Header = "_Lock Mini and Compact (" + (locked ? "On" : "Off") + ")";
            LockCompact.IsChecked = locked;
        }

        internal void ConfigureForecastRefresh(int seconds, Action<int> selected)
        {
            var menu = Get<MenuItem>("ForecastRefresh");
            const string format = "_Forecast refresh ({0} seconds)";
            menu.Header = string.Format(format, seconds);
            foreach (int interval in ForecastInterval.Options)
            {
                var option = new MenuItem {
                    Header = "_" + interval + " seconds", IsCheckable = true, IsChecked = interval == seconds
                };
                // Accessible toggles can change IsChecked directly, without a Click.
                option.Checked += delegate {
                    seconds = interval;
                    foreach (MenuItem other in menu.Items)
                        if (other != option) other.IsChecked = false;
                    menu.Header = string.Format(format, seconds);
                    selected(seconds);
                };
                option.Unchecked += delegate {
                    if (seconds == interval) option.IsChecked = true;
                };
                menu.Items.Add(option);
            }
        }

        public void ShowStartup(bool? enabled, string message)
        {
            string state = !enabled.HasValue ? "Unavailable" : enabled.Value ? "On" : "Off";
            Startup.Header = "Start with _Windows (" + state + ")";
            Startup.ToolTip = message ?? "Check usage in the background when you sign in to Windows.";
            Startup.IsChecked = enabled == true;
            Startup.IsCheckable = enabled.HasValue;
            Startup.IsEnabled = enabled.HasValue;
            Text("StartupNotice", message);
            Get<TextBlock>("StartupNotice").Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        }

        public Button Hide { get { return Get<Button>("Hide"); } }

        public readonly Appearance Appearance;
        internal readonly DashboardLayout Layout;

        Dashboard()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Dashboard.xaml"))
                Window = (Window)XamlReader.Load(stream);
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Controls.xaml"))
                Window.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
            Layout = new DashboardLayout(Window);
            Get<Border>("Bar").Loaded += delegate { ResizeBar(); };
            Get<Canvas>("BalanceTrack").SizeChanged += delegate { ResizeBar(); };
        }

        internal static Dashboard CreateCard(bool mini)
        {
            var card = new Dashboard();
            card.Layout.SetCompact(true, mini);
            return card;
        }

        public Dashboard(AppearanceChoice choice, ThemeCatalog catalog = null) : this()
        {
            miniMenu = CreateRecoveryMenu(MiniMode);
            compactMenu = CreateRecoveryMenu(CompactMode);
            ShowCompactCommand(false);
            var menu = Settings.ContextMenu;
            ConfigureMenu(Settings, AlwaysOnTop);
            var calendar = Get<TextBlock>("ResetCalendar");
            var reset = Get<MenuItem>("SetOneTimeReset");
            ConfigureMenu(calendar, reset);
            reset.Click += delegate {
                if (EditReset != null) EditReset();
                calendar.Focus();
            };
            ConfigureDailyHint();
            Settings.Click += delegate { menu.IsOpen = true; };
            Appearance = new Appearance(Window, Layout, choice, catalog);
            Window.SourceInitialized += delegate { Appearance.Apply(); };
        }

        void ConfigureMenu(FrameworkElement target, MenuItem first)
        {
            var menu = target.ContextMenu;
            menu.Resources.MergedDictionaries.Add(Window.Resources);
            menu.PlacementTarget = target;
            menu.FontSize = Window.FontSize;
            Layout.TextScaleChanged += scale => menu.FontSize = Window.FontSize * scale;
            target.IsVisibleChanged += delegate { if (!target.IsVisible) menu.IsOpen = false; };
            menu.Opened += delegate { first.Focus(); };
        }

        ContextMenu CreateRecoveryMenu(Button button)
        {
            var menu = new ContextMenu();
            var center = new MenuItem { Header = "Bring to Center" };
            menu.Items.Add(center);
            button.ContextMenu = menu;
            ConfigureMenu(button, center);

            // Capture the invocation point before the pointer moves onto the popup.
            // Keyboard and accessibility invocations use the close button itself.
            System.Drawing.Point? click = null;
            button.ContextMenuOpening += (sender, e) => {
                if (button.ContextMenu == menu && e.CursorLeft >= 0 && e.CursorTop >= 0)
                    click = System.Windows.Forms.Cursor.Position;
            };
            var area = System.Drawing.Rectangle.Empty;
            menu.Opened += delegate {
                var middle = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
                var point = click ?? new System.Drawing.Point((int)middle.X, (int)middle.Y);
                click = null;
                area = System.Windows.Forms.Screen.FromPoint(point).WorkingArea;
            };
            center.Click += delegate {
                if (button.ContextMenu == menu && CenterWidget != null) CenterWidget(area);
            };
            return menu;
        }

        internal void ShowCompactCommand(bool open, bool mini = false)
        {
            // Reserve the same combined width when either command becomes Close.
            MiniMode.Width = !open ? 52 : mini ? 70 : 36;
            CompactMode.Width = 134 - MiniMode.Width;
            if (!open || !mini) miniMenu.IsOpen = false;
            if (!open || mini) compactMenu.IsOpen = false;
            MiniMode.ContextMenu = open && mini ? miniMenu : null;
            CompactMode.ContextMenu = open && !mini ? compactMenu : null;
            SetCardCommand(MiniMode, "Mini", open, mini);
            SetCardCommand(CompactMode, "Compact", open, !mini);
        }

        static void SetCardCommand(Button button, string label, bool open, bool selected)
        {
            bool close = open && selected;
            button.Content = (close ? "Close _" : "_") + label;
            string name = close ? "Close " + label + " Window" : label + " mode";
            string help = close ? name + ". Right-click to bring it to the center of this screen." : open ? "Switch the separate window to " + label + "." :
                name + ". Shift-click or press Shift+Enter to keep the dashboard open. Press Escape to return.";
            button.ToolTip = help;
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            System.Windows.Automation.AutomationProperties.SetHelpText(button, help);
        }

        T Get<T>(string name) { return (T)Window.FindName(name); }
        void Text(string name, string value) { Get<TextBlock>(name).Text = value; }

        void ConfigureDailyHint()
        {
            var button = DailyMode;
            var tip = (ToolTip)button.ToolTip;
            tip.PlacementTarget = button;
            tip.FontSize = Window.FontSize;
            Layout.TextScaleChanged += scale => tip.FontSize = Window.FontSize * scale;

            // Leave hover to WPF. Focus can arrive without a preceding key event,
            // in which case the framework's keyboard tooltip does not open.
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ToolTipService.GetShowDuration(button)) };
            Action dismiss = () => {
                if (!timeout.IsEnabled) return;
                timeout.Stop();
                tip.IsOpen = false;
            };
            timeout.Tick += delegate { dismiss(); };
            button.GotKeyboardFocus += delegate {
                if (button.IsMouseOver || tip.IsOpen) return;
                tip.IsOpen = true;
                timeout.Start();
            };
            button.LostKeyboardFocus += delegate { dismiss(); };
            button.MouseEnter += delegate { dismiss(); };
            button.IsVisibleChanged += delegate { if (!button.IsVisible) dismiss(); };
            Window.Deactivated += delegate { dismiss(); };
        }

        void DrawRing(double fraction)
        {
            var meter = Get<Path>("Meter");
            var tip = Get<Grid>("MeterTip");
            tip.Visibility = fraction == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (fraction == 0)
            {
                meter.Data = Geometry.Empty;
                return;
            }

            // Share the arc endpoint and keep the sign upright, even for a tiny arc.
            double angle = 2 * Math.PI * Math.Max(-1, Math.Min(1, fraction));
            var end = new Point(66 + 61 * Math.Sin(angle), 66 - 61 * Math.Cos(angle));
            Canvas.SetLeft(tip, end.X - tip.Width / 2);
            Canvas.SetTop(tip, end.Y - tip.Height / 2);
            Get<Path>("MeterPlus").Visibility = fraction > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (Math.Abs(fraction) >= 1)
            {
                meter.Data = new EllipseGeometry(new Point(66, 66), 61, 61);
                return;
            }
            var path = new StreamGeometry();
            using (var context = path.Open())
            {
                context.BeginFigure(new Point(66, 5), false, false);
                context.ArcTo(end, new Size(61, 61), 0, Math.Abs(fraction) > .5,
                    fraction < 0 ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, false);
            }
            meter.Data = path;
        }

        PacingDisplay shown;

        void ResizeBar()
        {
            var bar = Get<Border>("Bar");
            var marker = Get<Border>("Marker");
            double width = Get<Canvas>("BalanceTrack").ActualWidth;
            bar.Width = shown == null ? 0 : width * shown.Remaining / 100;
            marker.Visibility = shown != null && shown.Target > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (shown != null)
                Canvas.SetLeft(marker, Math.Max(0, Math.Min(width - 4, width * shown.Target / 100 - 2)));
        }

        public TrayHint Draw(Plan last, DateTimeOffset now, bool checking, string error, string warning,
            int? allowanceTime = null, DateTimeOffset? oneTimeReset = null, int weeklyRingRange = WeeklyRingRange.Default)
        {
            shown = new PacingDisplay(last, now, checking, error, warning, mode, Layout.IsCompact,
                allowanceTime, oneTimeReset, weeklyRingRange);
            ((ToolTip)DailyMode.ToolTip).Content = shown.DailyHint;
            System.Windows.Automation.AutomationProperties.SetHelpText(DailyMode, shown.DailyHint);
            AllowanceTime.ToolTip = "Set daily allowance time (" + (allowanceTime.HasValue ?
                DateTime.Today.AddMinutes(allowanceTime.Value).ToShortTimeString() : "Automatic") + ")";
            var texts = shown.Texts;
            foreach (var item in texts)
            {
                if (item.Key != "ForecastLead" && item.Key != "ForecastResult")
                    Text(item.Key, item.Value);
            }
            SetForecast(texts["ForecastLead"], texts["ForecastResult"]);
            Get<TextBlock>("Notice").Visibility = texts["Notice"].Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            DrawRing(shown.Fraction);
            Refresh.IsEnabled = !checking;
            TrayLabel = shown.TrayLabel;
            ResizeBar();
            return shown.Tip;
        }

        void SetForecast(string lead, string result)
        {
            var label = Get<TextBlock>("Forecast");
            label.Visibility = Layout.IsCompact || lead.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            Get<Run>("ForecastLead").Text = lead;
            Get<Run>("ForecastResult").Text = result;
            System.Windows.Automation.AutomationProperties.SetName(label, lead + result);
        }
    }
}
