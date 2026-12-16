using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Pacer
{
    internal sealed class ThemePicker
    {
        internal readonly Window Window;
        internal readonly UniformGrid Choices;
        readonly ScrollViewer viewport;
        readonly Action<Theme> select;

        public ThemePicker(Window owner, ThemeCatalog catalog, Action<Theme> select)
        {
            this.select = select;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Themes.xaml"))
                Window = (Window)XamlReader.Load(stream);
            Window.Resources.MergedDictionaries.Add(owner.Resources);
            Window.Owner = owner;
            Choices = (UniformGrid)Window.FindName("Choices");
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
            string name = theme == null ? "System Default" : theme.Name;
            var option = new RadioButton
            {
                Style = (Style)Window.FindResource("Choice"),
                GroupName = "Themes", Content = name, Tag = theme,
                ToolTip = theme == null ? "Follow Windows appearance and accent" : theme.Description,
                TabIndex = 0
            };
            AutomationProperties.SetName(option, name);
            if (theme != null) Preview(option, ThemeColors.Custom(theme), theme.Swatches);
            option.Click += delegate { select(theme); };
            Choices.Children.Add(option);
        }

        static void Preview(RadioButton option, ThemeColors colors, Color[] swatches)
        {
            foreach (string key in new[] { "Surface", "Card", "Ink", "Secondary", "Track", "Graphic", "Edge",
                                           "Header", "HeaderText", "Badge", "BadgeEdge" })
                option.Resources["Demo" + key] = ThemeColors.Brush(colors[key]);
            option.Resources["DemoBorder"] = ThemeColors.Brush(colors["ControlBorder"]);
            option.Resources["DemoMeter"] = ThemeColors.Brush(colors["MeterColor"]);
            option.DataContext = swatches.Select(ThemeColors.Brush).ToArray();
        }

        internal void Update(Theme selected, bool? manual, ThemeColors system, bool contrast, double scale, string message)
        {
            var systemOption = (RadioButton)Choices.Children[0];
            Preview(systemOption, system, new[] { system["Ink"], system["Secondary"], system["Track"],
                system["Card"], system["Accent"] });
            foreach (RadioButton option in Choices.Children) option.IsChecked = !manual.HasValue && option.Tag == selected;
            string current = selected != null ? selected.Name : manual.HasValue ?
                (manual.Value ? "Windows dark" : "Windows light") : "System Default";
            ((TextBlock)Window.FindName("Summary")).Text = contrast ?
                "Windows contrast is active. Your selection will apply when it ends." :
                manual.HasValue ? current + "  ·  Choose System Default to follow Windows." :
                current + "  ·  Changes apply immediately.";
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
            Choices.Columns = Math.Max(1, Math.Min(4, (int)((viewport.ActualWidth - 18) / 225)));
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
            var option = Keyboard.FocusedElement as RadioButton;
            if (option == null) return;
            int index = Choices.Children.IndexOf(option);
            switch (e.Key)
            {
                case Key.Up: index -= Choices.Columns; break;
                case Key.Down: index += Choices.Columns; break;
                case Key.Left: --index; break;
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
        }
    }
}
