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
        internal readonly StackPanel Choices;
        readonly ScrollViewer viewport;
        readonly Action<Theme> select;

        public ThemePicker(Window owner, ThemeCatalog catalog, Action<Theme> select)
        {
            this.select = select;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Themes.xaml"))
                Window = (Window)XamlReader.Load(stream);
            Window.Resources.MergedDictionaries.Add(owner.Resources);
            Window.Owner = owner;
            Choices = (StackPanel)Window.FindName("Choices");
            viewport = (ScrollViewer)Window.FindName("Viewport");
            viewport.SizeChanged += delegate { Reflow(); };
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

            Add(null);
            foreach (var theme in catalog.Themes) Add(theme);
        }

        void Add(Theme theme)
        {
            var option = new RadioButton
            {
                Style = (Style)Window.FindResource("Choice"),
                GroupName = "Themes", Tag = theme, TabIndex = 0
            };
            Preview(option, theme);
            option.Click += delegate { select(theme); };
            Choices.Children.Add(option);
        }

        static void Preview(RadioButton option, Theme theme)
        {
            option.DataContext = new
            {
                Name = theme == null ? "System Default" : theme.Name,
                Description = theme == null ? "Follow Windows colors and appearance." : theme.Description,
                Mode = theme == null ? "Automatic" : theme.Dark ? "Dark" : "Light",
                Swatches = theme == null ? null : theme.Swatches.Select(ThemeColors.Brush).ToArray()
            };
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
                "Choose a theme to apply it immediately.";
            var notice = (TextBlock)Window.FindName("Message");
            notice.Text = message;
            notice.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
            var page = (DockPanel)Window.FindName("Page");
            page.LayoutTransform = new ScaleTransform(scale, scale);
            Window.MaxWidth = SystemParameters.WorkArea.Width;
            Window.MaxHeight = SystemParameters.WorkArea.Height;
            Reflow();
        }

        void Reflow()
        {
            Choices.Tag = viewport.ActualWidth < 480 ? "Compact" : "Wide";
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
            switch (e.Key)
            {
                case Key.Up:
                case Key.Left: --index; break;
                case Key.Down:
                case Key.Right: ++index; break;
                case Key.Home: index = 0; break;
                case Key.End: index = Choices.Children.Count - 1; break;
                case Key.Enter: select((Theme)option.Tag); e.Handled = true; return;
                default: return;
            }
            e.Handled = true;
            if (index < 0 || index >= Choices.Children.Count) return;
            var target = (RadioButton)Choices.Children[index];
            target.Focus();
            target.BringIntoView();
            select((Theme)target.Tag);
        }
    }
}
