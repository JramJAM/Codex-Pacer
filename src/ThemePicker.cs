// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Collections.Generic;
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
        internal readonly Grid Choices;
        internal sealed class Card
        {
            internal FrameworkElement Root;
            internal RadioButton Option;
            internal Button Toggle;
            internal Theme Current, Alternate;
            internal int Order;

            internal void Swap()
            {
                var previous = Current;
                Current = Alternate;
                Alternate = previous;
            }
        }

        internal readonly List<Card> Cards = new List<Card>();
        bool dark;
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
                var target = Cards.FirstOrDefault(item => item.Option.IsChecked == true) ?? Cards[0];
                target.Option.Focus();
                target.Root.BringIntoView();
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
                    double width = Math.Min(area.Width, 1056), height = Math.Min(area.Height, 730);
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
            // Keep independent previews through unrelated library edits in this picker.
            var overrides = new HashSet<string>(Cards.Where(c => c.Alternate != null &&
                c.Current.Dark != dark).Select(c => c.Current.Id), StringComparer.OrdinalIgnoreCase);
            dark = appearance.Dark;
            Cards.Clear();
            Choices.Children.Clear();
            Add(null, null);
            var grouped = new HashSet<Theme>();
            foreach (var theme in appearance.Catalog.Themes)
            {
                if (grouped.Contains(theme)) continue;
                var other = appearance.Catalog.Partner(theme);
                if (other == null) { Add(theme, null); continue; }
                grouped.Add(other);
                bool previewDark = overrides.Contains(theme.Id) || overrides.Contains(other.Id) ? !dark : dark;
                if (theme.Dark == previewDark) Add(theme, other);
                else Add(other, theme);
            }
            Resort();
        }

        void Refresh(bool removedActive)
        {
            Populate();
            if (removedActive) appearance.Select(null);
            else appearance.Apply();
        }

        void Add(Theme theme, Theme other)
        {
            var root = (FrameworkElement)((DataTemplate)Window.FindResource("PaletteCard")).LoadContent();
            var card = new Card {
                Root = root, Option = (RadioButton)root.FindName("Option"), Toggle = (Button)root.FindName("Switch"),
                Current = theme, Alternate = other, Order = Cards.Count
            };
            card.Option.Click += delegate { Select(card); };
            card.Toggle.Click += delegate {
                if (card.Alternate == null) return;
                card.Swap();
                Render(card);
                Resort();
                CheckSelection();
                Window.UpdateLayout();
                card.Root.BringIntoView();
            };
            Cards.Add(card);
            Render(card);
        }

        void Render(Card card)
        {
            var theme = card.Current;
            var other = card.Alternate;
            var name = theme == null ? "System Default" : theme.Name;
            var label = theme == null ? name : name + ", " + theme.Mode;
            var description = theme == null ? "" : theme.Description;
            AutomationProperties.SetName(card.Option, label);
            AutomationProperties.SetHelpText(card.Option, theme == null ? "Follow Windows colors and appearance." : description);
            card.Option.ToolTip = description.Length == 0 ? label : label + "\n" + description;
            StackPanel sample = null;
            if (theme != null)
            {
                // A fixed miniature uses authored colors, even when live UI text needs a fallback.
                sample = new StackPanel { IsHitTestVisible = false };
                var preview = (FrameworkElement)((DataTemplate)Window.FindResource("Sample")).LoadContent();
                foreach (var role in theme.Roles)
                    preview.Resources[role.Key] = ThemeColors.Brush(role.Value);
                var cover = new AlbumCover();
                cover.Update(theme);
                ((Border)preview.FindName("Landscape")).Child = cover;
                sample.Children.Add(preview);
                var swatches = new UniformGrid { Rows = 1, Height = 15, Margin = new Thickness(-1, 9, -1, 6) };
                foreach (var value in theme.Swatches)
                {
                    var chip = new Border { Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(3),
                        BorderThickness = new Thickness(1), Background = ThemeColors.Brush(value) };
                    chip.SetResourceReference(Border.BorderBrushProperty, "ControlBorder");
                    swatches.Children.Add(chip);
                }
                sample.Children.Add(swatches);
            }
            card.Root.DataContext = new
            {
                Name = name, Description = description, Sample = sample, Mode = theme == null ? "" : theme.Mode,
                Glyph = theme != null && theme.Dark ? "\uE708" : "\uE706",
                ToggleHelp = other == null ? "" : "Preview " + other.Name + " (" + other.Mode + "). Select the card to apply it.",
                SwitchVisibility = other != null ? Visibility.Visible : Visibility.Collapsed,
                SystemVisibility = theme == null ? Visibility.Visible : Visibility.Collapsed,
                BadgeVisibility = theme != null && other == null ? Visibility.Visible : Visibility.Collapsed,
                DetailVisibility = description.Length == 0 ? Visibility.Collapsed : Visibility.Visible
            };
        }

        void Select(Card card)
        {
            appearance.Select(card.Current);
            Window.UpdateLayout();
            card.Option.Focus();
            card.Root.BringIntoView();
        }

        void Resort()
        {
            Cards.Sort((a, b) => {
                if (a.Current == null || b.Current == null) return a.Order.CompareTo(b.Order);
                int byName = StringComparer.CurrentCultureIgnoreCase.Compare(a.Current.Name, b.Current.Name);
                return byName != 0 ? byName : a.Order.CompareTo(b.Order);
            });
            if (Choices.Children.Cast<UIElement>().SequenceEqual(Cards.Select(c => c.Root))) return;
            var focused = Choices.IsKeyboardFocusWithin ? Keyboard.FocusedElement : null;
            Choices.Children.Clear();
            foreach (var card in Cards) Choices.Children.Add(card.Root);
            Choices.ColumnDefinitions.Clear();
            Reflow();
            if (focused != null) focused.Focus();
        }

        void CheckSelection()
        {
            var selected = appearance.Active;
            foreach (var card in Cards)
                card.Option.IsChecked = !appearance.Manual.HasValue && card.Current == selected;
        }

        internal void Update(bool contrast, double scale, string message)
        {
            Window.Tag = contrast;
            if (dark != appearance.Dark)
            {
                dark = appearance.Dark;
                foreach (var card in Cards.Where(c => c.Alternate != null && c.Current.Dark != dark))
                {
                    card.Swap();
                    Render(card);
                }
                Resort();
            }
            CheckSelection();
            var selected = appearance.Active;
            bool? manual = appearance.Manual;
            string current = selected == null ? (manual.HasValue ? manual.Value ? "Dark mode" : "Light mode" : "System Default")
                : selected.Name + (appearance.Catalog.Partner(selected) == null ? "" : " (" + selected.Mode + ")");
            ((TextBlock)Window.FindName("Hint")).Text = contrast ?
                "Windows contrast is active. Your choice will apply when it ends." :
                Cards.Count == 1 ? "Use Add/remove themes to import a JSON theme or collection." :
                Cards.Any(c => c.Alternate != null) ? "Use the sun or moon to preview. Select a card to apply it." :
                manual.HasValue ? "Choose System Default to follow Windows." : "Choose a theme to apply it immediately.";
            var selection = (TextBlock)Window.FindName("Selection");
            selection.Text = current + " selected.";
            selection.ToolTip = selection.Text;
            var notice = (TextBlock)Window.FindName("Warning");
            notice.Text = message;
            notice.ToolTip = message;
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
            var focused = Cards.FirstOrDefault(c => c.Root.IsKeyboardFocusWithin);
            if (focused != null) Window.Dispatcher.InvokeAsync(() => {
                if (focused.Root.IsKeyboardFocusWithin) focused.Root.BringIntoView();
            }, System.Windows.Threading.DispatcherPriority.Loaded);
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
            int index = Cards.FindIndex(c => c.Option == option);
            if (index < 0) return;
            int columns = Choices.ColumnDefinitions.Count;
            switch (e.Key)
            {
                case Key.Up: index = Math.Max(0, index - columns); break;
                case Key.Left: --index; break;
                case Key.Down:
                    if (index == 0) index = 1;
                    else if (Grid.GetRow(Cards[index].Root) < Choices.RowDefinitions.Count - 1)
                        index = Math.Min(Choices.Children.Count - 1, index + columns);
                    else { e.Handled = true; return; }
                    break;
                case Key.Right: ++index; break;
                case Key.Home: index = 0; break;
                case Key.End: index = Choices.Children.Count - 1; break;
                case Key.Enter: break;
                default: return;
            }
            e.Handled = true;
            if (index < 0 || index >= Choices.Children.Count) return;
            Select(Cards[index]);
        }
    }
}
