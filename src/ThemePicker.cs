// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Pacer
{
    internal sealed class ThemePicker
    {
        internal readonly Window Window;
        internal readonly Grid Choices;
        readonly ScrollViewer viewport;
        readonly Appearance appearance;
        internal ThemeManager Manager { get; private set; }

        public ThemePicker(Window owner, Appearance appearance)
        {
            this.appearance = appearance;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Themes.xaml"))
                Window = (Window)XamlReader.Load(stream);
            Window.Resources.MergedDictionaries.Add(owner.Resources);
            Window.Owner = owner;
            Choices = (Grid)Window.FindName("Choices");
            viewport = (ScrollViewer)Window.FindName("Viewport");
            viewport.ScrollChanged += delegate(object sender, ScrollChangedEventArgs e)
            {
                if (e.ViewportWidthChange != 0) Reflow();
            };
            ((Button)Window.FindName("Done")).Click += delegate { Window.Close(); };
            Window.PreviewKeyDown += KeyDown;
            Window.Loaded += delegate
            {
                Reflow();
                var target = Choices.Children.Cast<RadioButton>().FirstOrDefault(item => item.IsChecked == true)
                    ?? (RadioButton)Choices.Children[0];
                target.Focus();
                target.BringIntoView();
            };

            bool compact = appearance.Catalog.Themes.Count == 0;
            if (compact) { Window.Width = 640; Window.Height = 310; }
            var manage = (Button)Window.FindName("Manage");
            manage.Click += delegate {
                Manager = new ThemeManager(Window, appearance, Refresh);
                Manager.Show();
                Manager = null;
                if (!Window.IsVisible) return;
                if (compact && appearance.Catalog.Themes.Count != 0)
                {
                    compact = false;
                    var area = SystemParameters.WorkArea;
                    double width = Math.Min(area.Width, 1056), height = Math.Min(area.Height, 858);
                    Window.Left = Math.Max(area.Left, Math.Min(area.Right - width, Window.Left + (Window.ActualWidth - width) / 2));
                    Window.Top = Math.Max(area.Top, Math.Min(area.Bottom - height, Window.Top + (Window.ActualHeight - height) / 2));
                    Window.Width = width;
                    Window.Height = height;
                }
                manage.Focus();
            };
            Populate();
        }

        void Populate()
        {
            Choices.Children.Clear();
            Choices.ColumnDefinitions.Clear();
            Add(null);
            foreach (var theme in appearance.Catalog.Themes) Add(theme);
            Reflow();
        }

        void Refresh(bool removedActive)
        {
            Populate();
            if (removedActive) appearance.Select(null);
            else appearance.Apply();
        }

        void Add(Theme theme)
        {
            var option = new RadioButton
            {
                Style = (Style)Window.FindResource("Choice"),
                GroupName = "Themes", Tag = theme, TabIndex = 0
            };
            // Keep the sample independent of both the live account and the active palette.
            if (theme != null)
            {
                var preview = (FrameworkElement)((DataTemplate)Window.FindResource("Miniature")).LoadContent();
                foreach (var token in ThemeColors.Custom(theme))
                    preview.Resources[token.Key] = ThemeColors.Brush(token.Value);
                option.Content = preview;
            }
            option.DataContext = new
            {
                Name = theme == null ? "System Default" : theme.Name,
                Description = theme == null ? "Follow Windows colors and appearance." : theme.Description,
                Mode = theme == null ? "Automatic" : theme.Dark ? "Dark" : "Light",
                Swatches = theme == null ? null : theme.Swatches.Select(ThemeColors.Brush).ToArray()
            };
            option.Click += delegate { appearance.Select(theme); };
            Choices.Children.Add(option);
        }

        internal void Update(Theme selected, bool? manual, bool contrast, double scale, string message)
        {
            Window.Tag = contrast;
            foreach (RadioButton option in Choices.Children) option.IsChecked = !manual.HasValue && option.Tag == selected;
            string current = selected != null ? selected.Name : manual.HasValue ?
                (manual.Value ? "Windows dark" : "Windows light") : "System Default";
            ((TextBlock)Window.FindName("Summary")).Text = contrast ?
                "Windows contrast is active. Your selection will apply when it ends." :
                manual.HasValue ? current + "  ·  Choose System Default to follow Windows." :
                Choices.Children.Count == 1 ? "Use Add/remove themes to import a JSON theme or collection." :
                "Choose a theme to apply it immediately.";
            ((TextBlock)Window.FindName("Selection")).Text = current + " selected.";
            var notice = (TextBlock)Window.FindName("Message");
            notice.Text = message;
            notice.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
            var page = (DockPanel)Window.FindName("Page");
            page.LayoutTransform = new ScaleTransform(scale, scale);
            Window.MaxWidth = SystemParameters.WorkArea.Width;
            Window.MaxHeight = SystemParameters.WorkArea.Height;
            Window.MinWidth = Math.Min(Window.MaxWidth, 330 * scale);
            Window.MinHeight = Math.Min(Window.MaxHeight, 310 * scale);
            Reflow();
        }

        void Reflow()
        {
            DockPanel.SetDock((UIElement)Window.FindName("Actions"),
                viewport.ViewportWidth < 470 ? Dock.Bottom : Dock.Right);
            int columns = Math.Max(1, Math.Min(3, (int)(viewport.ViewportWidth / 300)));
            if (Choices.ColumnDefinitions.Count == columns) return;
            Choices.ColumnDefinitions.Clear();
            Choices.RowDefinitions.Clear();
            for (int i = 0; i < columns; ++i) Choices.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumnSpan(Choices.Children[0], columns);
            Choices.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 1; i < Choices.Children.Count; ++i)
            {
                int column = (i - 1) % columns;
                if (column == 0) Choices.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(Choices.Children[i], 1 + (i - 1) / columns);
                Grid.SetColumn(Choices.Children[i], column);
            }
            var focused = Keyboard.FocusedElement as RadioButton;
            if (focused != null && Choices.Children.Contains(focused)) focused.BringIntoView();
        }

        void KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape || (e.Key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control))
            {
                e.Handled = true;
                if (e.Key == Key.Escape) Window.Close();
                else Application.Current.Shutdown();
                return;
            }
            var option = e.OriginalSource as RadioButton;
            if (option == null) return;
            int index = Choices.Children.IndexOf(option);
            int columns = Choices.ColumnDefinitions.Count;
            switch (e.Key)
            {
                case Key.Up: index = Math.Max(0, index - columns); break;
                case Key.Left: --index; break;
                case Key.Down:
                    if (index == 0) index = 1;
                    else if (Grid.GetRow(option) < Choices.RowDefinitions.Count - 1)
                        index = Math.Min(Choices.Children.Count - 1, index + columns);
                    else { e.Handled = true; return; }
                    break;
                case Key.Right: ++index; break;
                case Key.Home: index = 0; break;
                case Key.End: index = Choices.Children.Count - 1; break;
                case Key.Enter: appearance.Select((Theme)option.Tag); e.Handled = true; return;
                default: return;
            }
            e.Handled = true;
            if (index < 0 || index >= Choices.Children.Count) return;
            var target = (RadioButton)Choices.Children[index];
            target.Focus();
            target.BringIntoView();
            appearance.Select((Theme)target.Tag);
        }
    }
}
