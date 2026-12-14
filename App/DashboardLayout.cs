using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Pacer
{
    internal static class DashboardLayout
    {
        internal static void Attach(Window window)
        {
            var scroll = (ScrollViewer)window.FindName("DashboardScroll");
            scroll.ScrollChanged += (sender, e) => {
                if (e.OriginalSource == scroll && e.ViewportWidthChange != 0) Reflow(window);
            };
            window.PreviewKeyDown += (sender, e) => {
                if (Keyboard.Modifiers != ModifierKeys.None) return;
                if (e.Key == Key.PageDown) scroll.PageDown();
                else if (e.Key == Key.PageUp) scroll.PageUp();
                else return;
                e.Handled = true;
            };
        }

        internal static void Reflow(Window window)
        {
            var scroll = (ScrollViewer)window.FindName("DashboardScroll");
            var body = (StackPanel)window.FindName("Body");
            // Measure in text-scaled units. For very large text the outer
            // ScrollViewer keeps even the narrowest supported layout reachable.
            double scale = body.LayoutTransform.Value.M11;
            double viewport = scroll.ViewportWidth > 0 ? scroll.ViewportWidth : window.Width;
            double width = Math.Max(296, Math.Min(1080, Math.Floor(viewport / scale)));
            if (body.Width == width) return;
            body.Width = width;
            bool compact = width < 425;
            bool stacked = width < 380;
            bool wide = width >= 860;
            double inset = compact ? 12 : 22;
            ((Border)window.FindName("DashboardHeader")).Padding = new Thickness(inset, 16, inset, 8);
            ((TextBlock)window.FindName("Heading")).FontSize = compact ? 19 : 23;
            ((StackPanel)window.FindName("MainContent")).Margin = new Thickness(inset, 8, inset, 18);
            var modes = (UniformGrid)window.FindName("Modes");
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
            details.Margin = wide ? new Thickness(16, 0, 0, 0) : new Thickness(0, 12, 0, 0);
            ((Border)window.FindName("Overview")).Padding = new Thickness(compact ? 14 : 20);
            ((Border)window.FindName("Times")).Padding = compact ?
                new Thickness(10, 14, 10, 14) : new Thickness(17, 14, 17, 14);
            var dial = (Grid)window.FindName("Dial");
            DockPanel.SetDock(dial, stacked ? Dock.Top : Dock.Left);
            dial.Margin = stacked ? new Thickness(0, 0, 0, 14) : new Thickness(0, 0, 21, 0);

            DockPanel.SetDock((CheckBox)window.FindName("SleepToggle"), compact ? Dock.Top : Dock.Left);
            var fields = (StackPanel)window.FindName("SleepFields");
            fields.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            fields.Margin = new Thickness(0, compact ? 8 : 0, 0, 0);
            var actions = (StackPanel)window.FindName("Actions");
            DockPanel.SetDock(actions, stacked ? Dock.Bottom : Dock.Right);
            actions.Margin = new Thickness(0, stacked ? 8 : 0, 0, 0);
        }
    }
}
