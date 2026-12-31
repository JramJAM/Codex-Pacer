// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Pacer
{
    internal sealed class DashboardLayout
    {
        readonly Window window;
        readonly ScrollViewer scroll;
        readonly StackPanel body, main;
        internal bool IsMini { get; private set; }
        internal bool IsCompact { get; private set; }
        internal event Action<double> TextScaleChanged;
        internal double TextScale { get; private set; }

        internal DashboardLayout(Window window)
        {
            this.window = window;
            TextScale = 1;
            scroll = (ScrollViewer)window.FindName("DashboardScroll");
            body = (StackPanel)window.FindName("Body");
            main = (StackPanel)window.FindName("MainContent");
            main.SizeChanged += delegate { if (IsCompact) QueueFit(); };
            window.SourceInitialized += delegate {
                if (IsCompact) return;
                MeasureDashboard();
                // Seed placement with the measured client width before the frame is available.
                window.Width = Math.Ceiling(body.Width * MinimumDensity * TextScale);
            };
            window.Loaded += delegate { FitDashboard(); };
            window.DpiChanged += delegate {
                window.Dispatcher.BeginInvoke(new Action(() => {
                    if (IsCompact) LayoutWidget();
                    else MeasureDashboard();
                }));
            };
            window.IsVisibleChanged += delegate { if (window.IsVisible) QueueFit(); };
            scroll.SizeChanged += delegate { if (IsCompact) LayoutWidget(); else QueueFit(); };
            scroll.ScrollChanged += (sender, e) => {
                if (e.OriginalSource == scroll && (e.ExtentHeightChange != 0 || e.ExtentWidthChange != 0))
                    QueueFit();
            };
            window.PreviewKeyDown += (sender, e) => {
                if (!window.IsHitTestVisible || Keyboard.Modifiers != ModifierKeys.None || e.OriginalSource is Slider) return;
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
                if (IsCompact) LayoutWidget();
            }
            MeasureDashboard();
        }

        internal void SetCompactInput(bool locked)
        {
            var controls = IsCompact && !locked ? Visibility.Visible : Visibility.Collapsed;
            ((Button)window.FindName("SwitchPacing")).Visibility = controls;
            ((Button)window.FindName("ReturnDashboard")).Visibility = IsMini ? Visibility.Collapsed : controls;
            window.IsHitTestVisible = !locked;
            window.ShowActivated = !locked;
            if (locked && window.IsMouseCaptureWithin) Mouse.Capture(null);
            if (locked && window.IsKeyboardFocusWithin) Keyboard.ClearFocus();
        }

        internal void SetCompact(bool compact, bool mini = false)
        {
            IsCompact = compact;
            IsMini = compact && mini;
            window.Resources["WidgetRadius"] = new CornerRadius(IsMini ? MiniDiameter / 2 : 14);
            window.Resources["WidgetFocusRadius"] = new CornerRadius(IsMini ? MiniDiameter / 2 - 3 : 11);
            ((StackPanel)window.FindName("OverviewContent")).VerticalAlignment =
                IsMini ? VerticalAlignment.Center : VerticalAlignment.Stretch;
            ((UIElement)window.FindName("DialDetails")).Visibility = IsMini ? Visibility.Collapsed : Visibility.Visible;
            ((UIElement)window.FindName("Notices")).Visibility = IsMini ? Visibility.Collapsed : Visibility.Visible;
            scroll.VerticalScrollBarVisibility = compact ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility = compact ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden;
            body.VerticalAlignment = compact ? VerticalAlignment.Center : VerticalAlignment.Stretch;
            body.UseLayoutRounding = !IsMini;

            SetCompactInput(false);
            foreach (string id in new[] { "DashboardHeader", "Modes", "Spent", "BalanceDivider",
                "WeeklyBalance", "BalanceMeter", "Details" })
                ((UIElement)window.FindName(id)).Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            ((TextBlock)window.FindName("CompactSummary")).Visibility = compact && !IsMini ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)window.FindName("Goal")).Margin = new Thickness(0, 2, 0, compact ? 4 : 13);
            var overview = (Border)window.FindName("Overview");
            overview.BorderThickness = new Thickness(compact ? 0 : 1);
            overview.CornerRadius = new CornerRadius(compact ? 0 : 10);
            scroll.SetResourceReference(Control.BackgroundProperty, compact ? "Card" : "Surface");
            scroll.ScrollToHome();
            if (compact) LayoutWidget();
            else MeasureDashboard();
        }

        const double MinimumDensity = .86;
        const double NarrowInset = 12;
        const double CardPadding = 10;
        bool fitPending;

        void QueueFit()
        {
            if (IsMini || fitPending) return;
            fitPending = true;
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => {
                fitPending = false;
                if (IsCompact) FitCompact();
                else FitDashboard();
            }));
        }

        TextBlock Probe(TextBlock source)
        {
            var probe = new TextBlock {
                FontFamily = source.FontFamily, FontSize = source.FontSize, FontStyle = source.FontStyle,
                FontWeight = source.FontWeight, FontStretch = source.FontStretch, Margin = source.Margin,
                UseLayoutRounding = true
            };
            VisualTreeHelper.SetRootDpi(probe, VisualTreeHelper.GetDpi(window));
            TextOptions.SetTextFormattingMode(probe, TextOptions.GetTextFormattingMode(source));
            return probe;
        }

        void MeasureDashboard()
        {
            if (IsCompact) return;
            var actions = (StackPanel)window.FindName("Actions");
            var status = (TextBlock)window.FindName("Status");
            var probe = Probe(status);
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
            double footerWidth = Math.Ceiling(actions.DesiredSize.Width + label) + 2;

            // Measure both runs even in Daily mode or while waiting for a reading.
            var forecast = Probe((TextBlock)window.FindName("Forecast"));
            forecast.Inlines.Add(new Run(PacingDisplay.ResetLead));
            forecast.Inlines.Add(new Run(PacingDisplay.ResetResult) {
                FontWeight = ((Run)window.FindName("ForecastResult")).FontWeight
            });
            forecast.Measure(unconstrained);
            var border = ((Border)window.FindName("Overview")).BorderThickness;
            double card = forecast.DesiredSize.Width + 2 * CardPadding + border.Left + border.Right;
            body.HorizontalAlignment = HorizontalAlignment.Left;
            body.Width = Math.Ceiling(Math.Max(footerWidth, card) + 2 * NarrowInset);
            body.LayoutTransform = new ScaleTransform(MinimumDensity * TextScale, MinimumDensity * TextScale);
            LayoutCards(body.Width);
            QueueFit();
        }

        void FitDashboard()
        {
            if (!window.IsVisible || IsCompact || window.WindowState != WindowState.Normal || scroll.ActualWidth <= 0) return;
            // The body has a fixed width, so a temporary scrollbar cannot change
            // line breaks. Only scroll if the desktop cannot fit the minimum.
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            var work = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
            var dpi = VisualTreeHelper.GetDpi(window);
            double maxWidth = Math.Floor(work.Width / dpi.DpiScaleX);
            double maxHeight = Math.Floor(work.Height / dpi.DpiScaleY);
            double width = body.DesiredSize.Width + window.ActualWidth - scroll.ActualWidth;
            double height = body.DesiredSize.Height + window.ActualHeight - scroll.ActualHeight;
            if (height > maxHeight) width += SystemParameters.VerticalScrollBarWidth;
            // After a temporary notice disappears, two automatic scrollbars can
            // keep each other visible. Only reserve horizontal scrolling when
            // the measured dashboard cannot fit the desktop.
            scroll.HorizontalScrollBarVisibility = width > maxWidth
                ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
            if (width > maxWidth) height += SystemParameters.HorizontalScrollBarHeight;
            width = Math.Min(maxWidth, Math.Ceiling(Math.Round(width, 6)));
            height = Math.Min(maxHeight, Math.Ceiling(Math.Round(height, 6)));
            if (window.Left + width > work.Right / dpi.DpiScaleX) window.Left = work.Right / dpi.DpiScaleX - width;
            if (window.Top + height > work.Bottom / dpi.DpiScaleY) window.Top = work.Bottom / dpi.DpiScaleY - height;
            // Lower the old minimum before asking WPF to shrink the native window.
            window.MinWidth = width;
            window.MinHeight = height;
            window.Width = width;
            window.Height = height;
        }

        // Beyond the 132-unit track, allow for the signed tip and the outer
        // five units used by the keyboard focus and pressed borders.
        const double MiniDiameter = 148;
        internal static int MiniSize(double textScale)
        {
            return (int)Math.Ceiling(MiniDiameter * MinimumDensity * textScale);
        }

        internal static int CompactHeight(double textScale)
        {
            return (int)Math.Ceiling(134 * textScale);
        }

        void LayoutWidget()
        {
            double scale = MinimumDensity * TextScale;
            body.HorizontalAlignment = HorizontalAlignment.Stretch;
            body.Width = double.NaN;
            body.LayoutTransform = new ScaleTransform(scale, scale);
            LayoutCards(scroll.ActualWidth / scale);
            QueueFit();
        }

        void FitCompact()
        {
            if (IsMini || !window.IsVisible || window.WindowState != WindowState.Normal) return;
            // The vertical StackPanel measures its children without a height limit,
            // even with scrolling disabled. Include wrapped text and both notices.
            double height = main.DesiredSize.Height * MinimumDensity * TextScale;
            WindowPlacement.FitCompactHeight(window, Math.Max(CompactHeight(TextScale), height));
        }

        double CompactInputHeight()
        {
            // Fill the normal card to the closest physical pixel without letting
            // the rounded layout transform push it into the next pixel.
            double dpi = VisualTreeHelper.GetDpi(window).DpiScaleY;
            double pixels = Math.Round(CompactHeight(TextScale) * dpi);
            double scale = MinimumDensity * TextScale;
            double height = Math.Round(pixels / scale);
            if (Math.Round(height * scale) > pixels) --height;
            return height / dpi;
        }

        void LayoutCards(double width)
        {
            ((Border)window.FindName("DashboardHeader")).Padding = new Thickness(NarrowInset, 8, NarrowInset, 8);
            ((TextBlock)window.FindName("Heading")).FontSize = width < 400 ? 15 : width < 445 ? 19 : 23;
            main.Margin = IsCompact ?
                new Thickness(0) : new Thickness(NarrowInset, 2, NarrowInset, 8);
            var overview = (Border)window.FindName("Overview");
            // Keep the minimum independent of the current window height so
            // dismissing a warning always returns the card to its normal size.
            overview.MinHeight = IsMini ? MiniDiameter : IsCompact ? CompactInputHeight() : 0;
            // Trade horizontal padding for width without scaling the dial or text.
            overview.Padding = IsMini ? new Thickness(0) : IsCompact ? new Thickness(3, CardPadding, 3, CardPadding) : new Thickness(CardPadding);
            bool stacked = !IsCompact && width < 380;
            var dial = (Grid)window.FindName("Dial");
            DockPanel.SetDock(dial, stacked || IsMini ? Dock.Top : Dock.Left);
            dial.Margin = IsMini ? new Thickness(0) : stacked ? new Thickness(0, 0, 0, 14) : new Thickness(0, 0, IsCompact ? 2 : 21, 0);
        }
    }
}
