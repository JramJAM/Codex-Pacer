using System;
using System.Windows;
using System.Windows.Automation;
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
        internal double TextScale { get; private set; }

        internal DashboardLayout(Window window)
        {
            this.window = window;
            TextScale = 1;
            scroll = (ScrollViewer)window.FindName("DashboardScroll");
            body = (StackPanel)window.FindName("Body");
            scroll.SizeChanged += delegate { Reflow(); };
            scroll.ScrollChanged += (sender, e) => {
                if (e.OriginalSource == scroll && e.ViewportWidthChange != 0) Reflow();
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
            TextScale = scale;
            Reflow();
        }

        internal void SetCompact(bool compact)
        {
            IsCompact = compact;
            foreach (string id in new[] { "DashboardHeader", "Modes", "Spent", "BalanceDivider",
                "WeeklyBalance", "BalanceMeter", "FullSettings", "Hide" })
                ((UIElement)window.FindName(id)).Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            ((TextBlock)window.FindName("CompactSummary")).Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)window.FindName("Goal")).Margin = new Thickness(0, 2, 0, compact ? 5 : 13);
            var toggle = (Button)window.FindName("CompactMode");
            toggle.Content = compact ? "_Full view" : "_Compact";
            string action = compact ? "Return to full dashboard" : "Compact mode";
            toggle.ToolTip = action;
            AutomationProperties.SetName(toggle, action);
            scroll.ScrollToHome();
            Reflow(true);
        }

        void Reflow(bool force = false)
        {
            // Use the client size in DIPs, independent of scrollbar visibility.
            // At the default window size keep the original proportions. Stop
            // shrinking at roughly 12 DIP body text, then reflow or scroll.
            double fit = Math.Min(scroll.ActualWidth / 460, scroll.ActualHeight / 730);
            double density = Math.Max(.86, Math.Min(1, fit));
            double scale = density * TextScale;
            double viewport = scroll.ViewportWidth > 0 ? scroll.ViewportWidth : window.Width;
            // Leave one DIP for rounding at fractional display scales.
            double width = Math.Max(296, Math.Min(1080, Math.Floor((viewport - 1) / scale)));
            if (!force && body.Width == width && body.LayoutTransform.Value.M11 == scale) return;
            body.LayoutTransform = new ScaleTransform(scale, scale);
            bool tight = IsCompact || density < .96;
            body.Width = width;
            bool compact = width < 425;
            bool stacked = width < 380;
            bool wide = !IsCompact && width >= (tight ? 830 : 860);
            double gap = tight ? 8 : 12;
            double inset = compact || tight ? 12 : 22;
            ((Border)window.FindName("DashboardHeader")).Padding = new Thickness(inset, tight ? 8 : 16, inset, 8);
            ((TextBlock)window.FindName("Heading")).FontSize = compact ? 19 : 23;
            ((StackPanel)window.FindName("MainContent")).Margin = new Thickness(inset, IsCompact ? 8 : tight ? 2 : 8, inset, tight ? 8 : 18);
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
            ((CheckBox)window.FindName("Startup")).Margin = new Thickness(2, tight ? 8 : 17, 0, 0);
            ((DockPanel)window.FindName("Footer")).Margin = new Thickness(0, IsCompact ? 0 : tight ? 8 : 17, 0, 0);
            var dial = (Grid)window.FindName("Dial");
            DockPanel.SetDock(dial, stacked ? Dock.Top : Dock.Left);
            dial.Margin = stacked ? new Thickness(0, 0, 0, 14) : new Thickness(0, 0, 21, 0);

            DockPanel.SetDock((CheckBox)window.FindName("SleepToggle"), compact ? Dock.Top : Dock.Left);
            var fields = (StackPanel)window.FindName("SleepFields");
            fields.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            fields.Margin = new Thickness(0, compact ? 8 : 0, 0, 0);
            var actions = (StackPanel)window.FindName("Actions");
            bool separateRow = IsCompact ? width < 345 : width < 415;
            DockPanel.SetDock(actions, separateRow ? Dock.Bottom : Dock.Right);
            actions.Margin = new Thickness(0, separateRow ? 8 : 0, 0, 0);
            foreach (Button button in actions.Children)
                button.Padding = new Thickness(width < 350 ? 6 : 10, 7, width < 350 ? 6 : 10, 7);
        }
    }
}
