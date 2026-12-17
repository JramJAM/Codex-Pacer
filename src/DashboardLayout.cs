using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Pacer
{
    internal sealed class DashboardLayout
    {
        readonly Window window;
        readonly ScrollViewer scroll;
        readonly StackPanel body;
        internal bool IsCompact { get; private set; }
        internal event Action<double> TextScaleChanged;
        internal double TextScale { get; private set; }

        internal DashboardLayout(Window window)
        {
            this.window = window;
            TextScale = 1;
            scroll = (ScrollViewer)window.FindName("DashboardScroll");
            body = (StackPanel)window.FindName("Body");
            window.SourceInitialized += delegate { MeasureFooter(); };
            window.DpiChanged += delegate { window.Dispatcher.BeginInvoke(new Action(MeasureFooter)); };
            window.SizeChanged += (sender, e) => {
                if (e.WidthChanged || !AtMinimum) constrainedHeight = null;
            };
            scroll.SizeChanged += delegate { UpdateWidth(); Reflow(); };
            scroll.ScrollChanged += (sender, e) => {
                if (e.OriginalSource != scroll) return;
                if (e.ViewportWidthChange != 0) Reflow();
                if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0 || e.ViewportWidthChange != 0)
                    window.Dispatcher.BeginInvoke(new Action(UpdateMinimum));
            };
            window.PreviewKeyDown += (sender, e) => {
                if (Keyboard.Modifiers != ModifierKeys.None) return;
                if (e.Key == Key.PageDown) scroll.PageDown();
                else if (e.Key == Key.PageUp) scroll.PageUp();
                else return;
                e.Handled = true;
            };
        }

        internal void SetTextScale(double scale)
        {
            // Windows regional settings can change independently of text scaling.
            if (TextScale != scale)
            {
                TextScale = scale;
                if (TextScaleChanged != null) TextScaleChanged(scale);
                if (IsCompact) Reflow();
            }
            MeasureFooter();
        }

        internal void SetCompact(bool compact)
        {
            IsCompact = compact;
            foreach (string id in new[] { "DashboardHeader", "Modes", "Spent", "BalanceDivider",
                "WeeklyBalance", "BalanceMeter", "Details" })
                ((UIElement)window.FindName(id)).Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            ((TextBlock)window.FindName("CompactSummary")).Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)window.FindName("Goal")).Margin = new Thickness(0, 2, 0, compact ? 6 : 13);
            var overview = (Border)window.FindName("Overview");
            overview.BorderThickness = new Thickness(compact ? 0 : 1);
            overview.CornerRadius = new CornerRadius(compact ? 0 : 10);
            scroll.SetResourceReference(Control.BackgroundProperty, compact ? "Card" : "Surface");
            scroll.ScrollToHome();
            if (compact) Reflow(true);
            else MeasureFooter();
        }

        const double MinimumDensity = .86;
        const double NarrowInset = 12;
        double footerWidth;
        double MinimumBodyWidth { get { return IsCompact ? 296 : footerWidth + 2 * NarrowInset; } }

        void MeasureFooter()
        {
            if (IsCompact) return;
            var actions = (StackPanel)window.FindName("Actions");
            var status = (TextBlock)window.FindName("Status");
            var probe = new TextBlock {
                FontFamily = status.FontFamily, FontSize = status.FontSize, FontStyle = status.FontStyle,
                FontWeight = status.FontWeight, FontStretch = status.FontStretch, Margin = status.Margin,
                UseLayoutRounding = true
            };
            VisualTreeHelper.SetRootDpi(probe, VisualTreeHelper.GetDpi(window));
            TextOptions.SetTextFormattingMode(probe, TextOptions.GetTextFormattingMode(status));
            var unconstrained = new Size(double.PositiveInfinity, double.PositiveInfinity);
            actions.Measure(unconstrained);
            double label = 0;
            Action<string> include = value => {
                probe.Text = value;
                probe.Measure(unconstrained);
                label = Math.Max(label, probe.DesiredSize.Width);
            };
            // Reserve a full-length short time for both halves of the day, even
            // during a refresh when the dashboard has no timestamp to measure.
            include("Checking Codex…");
            include("No current reading");
            include(status.Text);
            foreach (int hour in new[] { 11, 23 })
            {
                string time = DateTime.Today.AddHours(hour).AddMinutes(58).ToShortTimeString();
                include("Updated " + time);
                include("Last read " + time);
            }
            // Allow for independent rounding of the label and button edges.
            footerWidth = Math.Ceiling(actions.DesiredSize.Width + label) + 2;
            UpdateWidth();
            Reflow(true);
        }

        void UpdateWidth()
        {
            if (IsCompact || footerWidth == 0 || window.ResizeMode != ResizeMode.CanResize ||
                window.WindowState != WindowState.Normal) return;
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            double dpi = VisualTreeHelper.GetDpi(window).DpiScaleX;
            var work = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
            double frame = scroll.ActualWidth > 0 ? window.ActualWidth - scroll.ActualWidth : 16;
            // When the screen caps the height, leave space for vertical scrolling
            // so large type doesn't push the last button out of the viewport.
            double bar = window.ActualHeight >= Math.Floor(work.Height / dpi) - 1 &&
                scroll.ComputedVerticalScrollBarVisibility == Visibility.Visible ?
                SystemParameters.VerticalScrollBarWidth : 0;
            double minimum = Math.Ceiling(MinimumBodyWidth * MinimumDensity * TextScale + 1 + frame + bar);
            minimum = Math.Min(minimum, Math.Floor(work.Width / dpi));
            if (window.IsVisible && minimum > window.ActualWidth && window.Left + minimum > work.Right / dpi)
                window.Left = work.Right / dpi - minimum;
            window.MinWidth = minimum;
        }

        double tightHeight, measuredWidth;
        double? constrainedHeight;

        bool AtMinimum
        {
            get { return Math.Abs(window.ActualHeight - window.MinHeight) *
                VisualTreeHelper.GetDpi(window).DpiScaleY < 1; }
        }

        internal void FitAfterModeChange()
        {
            if (!window.IsVisible || IsCompact || window.WindowState != WindowState.Normal) return;

            // Capture the old minimum before WPF lays out the new forecast.
            // A taller mode may temporarily exceed a manually chosen height.
            double preferred = AtMinimum ? constrainedHeight ?? 0 : window.ActualHeight;
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => {
                if (!window.IsVisible || IsCompact || window.WindowState != WindowState.Normal) return;
                window.Height = Math.Max(window.MinHeight, preferred);
                constrainedHeight = preferred > 0 && preferred < window.MinHeight ? (double?)preferred : null;
            }));
        }

        void UpdateMinimum()
        {
            if (!window.IsVisible || IsCompact || window.WindowState != WindowState.Normal || scroll.ViewportHeight <= 0) return;
            // Measure the tight layout at the full client width. A temporary vertical
            // scrollbar must not make the text wrap and inflate the minimum.
            ApplyLayout(MinimumDensity, scroll.ActualWidth, false);
            body.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            tightHeight = body.DesiredSize.Height;
            if (body.DesiredSize.Width > scroll.ActualWidth)
                tightHeight += SystemParameters.HorizontalScrollBarHeight;
            double height = tightHeight + window.ActualHeight - scroll.ActualHeight;
            Reflow();
            var screen = System.Windows.Forms.Screen.FromHandle(
                new System.Windows.Interop.WindowInteropHelper(window).Handle);
            double dpi = VisualTreeHelper.GetDpi(window).DpiScaleY;
            // Fractional DPI can leave a whole-DIP height a few floating-point
            // bits above the integer, making the minimum oscillate by one DIP.
            double minimum = Math.Min(Math.Floor(screen.WorkingArea.Height / dpi), Math.Ceiling(Math.Round(height, 6)));
            if (minimum > window.ActualHeight)
            {
                // A saved short window may already be at the bottom of the desktop.
                double lastTop = screen.WorkingArea.Bottom / dpi - minimum;
                if (window.Top > lastTop) window.Top = lastTop;
            }
            // Only follow a falling minimum when widening a minimum-height
            // dashboard. Keep extra height that the user chose independently.
            bool follow = measuredWidth > 0 && window.ActualWidth > measuredWidth && AtMinimum &&
                minimum < window.MinHeight && !constrainedHeight.HasValue;
            measuredWidth = window.ActualWidth;
            window.MinHeight = minimum;
            if (follow) window.Height = minimum;
            UpdateWidth();
        }

        void Reflow(bool force = false)
        {
            // Use the client size in DIPs, independent of scrollbar visibility.
            // At the default window size keep the original proportions. Stop
            // shrinking at roughly 12 DIP body text, then reflow or scroll.
            double normalHeight = ((RadioButton)window.FindName("WeeklyMode")).IsChecked == true ? 650 : 575;
            double referenceHeight = IsCompact ? 730 : Math.Max(normalHeight, (tightHeight + 1) / MinimumDensity);
            double fit = Math.Min(scroll.ActualWidth / 460, scroll.ActualHeight / referenceHeight);
            double density = Math.Max(MinimumDensity, Math.Min(1, fit));
            // At the minimum, a scrollbar left over from a smaller saved size
            // can cause an extra wrapped line that keeps the scrollbar visible.
            bool fits = !IsCompact && density == MinimumDensity && scroll.ActualHeight >= tightHeight;
            double viewport = !fits && scroll.ComputedVerticalScrollBarVisibility == Visibility.Visible ?
                scroll.ViewportWidth : scroll.ActualWidth;
            ApplyLayout(density, viewport > 0 ? viewport : window.Width, force);
        }

        void ApplyLayout(double density, double viewport, bool force)
        {
            // Tall windows and large text must also fit a single footer row.
            if (!IsCompact)
                density = Math.Max(MinimumDensity, Math.Min(density, (viewport - 1) / (MinimumBodyWidth * TextScale)));
            double scale = density * TextScale;
            double width = Math.Max(MinimumBodyWidth, Math.Min(1080, Math.Floor((viewport - 1) / scale)));
            // The body already fits the chosen viewport down to its minimum width.
            // Avoid letting two automatic bars keep each other visible at startup.
            scroll.HorizontalScrollBarVisibility = viewport >= MinimumBodyWidth * scale ?
                ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            if (!force && !IsCompact && body.Width == width && body.LayoutTransform.Value.M11 == scale) return;
            body.HorizontalAlignment = IsCompact ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            body.Width = IsCompact && scroll.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled ?
                double.NaN : width;
            body.LayoutTransform = new ScaleTransform(scale, scale);
            ((Border)window.FindName("Overview")).MinHeight = IsCompact ? Math.Floor(scroll.ActualHeight / scale) : 0;
            bool tight = IsCompact || density < .96;
            bool compact = width < 425;
            bool stacked = width < (IsCompact ? 350 : 380);
            double gap = tight ? 8 : 12;
            double inset = compact || tight || width < footerWidth + 44 ? NarrowInset : 22;
            bool wide = !IsCompact && width >= (tight ? 830 : 860) &&
                width - 2 * inset >= 2 * (footerWidth + 16);
            ((Border)window.FindName("DashboardHeader")).Padding = new Thickness(inset, tight ? 8 : 16, inset, 8);
            // Leave room for all three header buttons and the days badge.
            ((TextBlock)window.FindName("Heading")).FontSize = width < 400 ? 15 : width < 445 ? 19 : 23;
            ((StackPanel)window.FindName("MainContent")).Margin = IsCompact ?
                new Thickness(0) : new Thickness(inset, tight ? 2 : 8, inset, tight ? 8 : 18);
            var modes = (UniformGrid)window.FindName("Modes");
            modes.Margin = new Thickness(0, 0, 0, gap);
            modes.Rows = width < 325 ? 2 : 1;
            modes.Columns = width < 325 ? 1 : 2;
            ((RadioButton)window.FindName("DailyMode")).Margin = modes.Rows == 2 ?
                new Thickness(0, 0, 0, 3) : new Thickness(0, 0, 3, 0);
            ((RadioButton)window.FindName("WeeklyMode")).Margin = modes.Rows == 2 ?
                new Thickness(0, 3, 0, 0) : new Thickness(3, 0, 0, 0);

            var columns = (Grid)window.FindName("Columns");
            var details = (StackPanel)window.FindName("Details");
            columns.ColumnDefinitions[1].Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Grid.SetColumn(details, wide ? 1 : 0);
            Grid.SetRow(details, wide ? 0 : 1);
            details.Margin = wide ? new Thickness(16, 0, 0, 0) : new Thickness(0, gap, 0, 0);
            ((Border)window.FindName("Overview")).Padding = new Thickness(tight ? 10 : compact ? 14 : 20);
            double side = compact || tight ? 10 : 17;
            double vertical = tight ? 7 : 14;
            ((Border)window.FindName("Times")).Padding = new Thickness(side, vertical, side, vertical);
            ((Border)window.FindName("BalanceDivider")).Margin = tight ?
                new Thickness(0, 8, 0, 8) : new Thickness(0, 20, 0, 15);
            double separator = tight ? 6 : 13;
            ((Border)window.FindName("TimeDivider")).Margin = new Thickness(0, separator, 0, separator);
            ((DockPanel)window.FindName("Footer")).Margin = new Thickness(0, tight ? 8 : 17, 0, 0);
            var dial = (Grid)window.FindName("Dial");
            DockPanel.SetDock(dial, stacked ? Dock.Top : Dock.Left);
            dial.Margin = stacked ? new Thickness(0, 0, 0, 14) : new Thickness(0, 0, IsCompact ? 14 : 21, 0);
        }
    }
}
