using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace Pacer
{
    internal static class ThemeTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Theme UI failed at " + step);
        }

        static Color Token(Window window, string key)
        {
            return ((SolidColorBrush)window.FindResource(key)).Color;
        }

        static void CheckAppearanceButton(Window window, bool dark)
        {
            var button = (Button)window.FindName("SwitchAppearance");
            string action = dark ? "Switch to light mode" : "Switch to dark mode";
            Check(button.IsEnabled && (string)button.ToolTip == action &&
                System.Windows.Automation.AutomationProperties.GetName(button) == action &&
                ((UIElement)window.FindName("MoonIcon")).IsVisible == dark &&
                ((UIElement)window.FindName("SunIcon")).IsVisible != dark, "current mode and next action");
        }

        static void Click(RadioButton card)
        {
            card.Focus();
            card.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
        }

        static void CheckBadge(Window window, string name, bool contrast = false)
        {
            var label = (TextBlock)window.FindName("Days");
            var badge = (Border)label.Parent;
            var header = (Border)window.FindName("DashboardHeader");
            var background = ((SolidColorBrush)header.Background).Color;
            var fill = ((SolidColorBrush)badge.Background).Color;
            var edge = ((SolidColorBrush)badge.BorderBrush).Color;
            var text = ((SolidColorBrush)label.Foreground).Color;
            Check(Appearance.Contrast(fill, text) >= 4.5 &&
                Appearance.Contrast(background, Token(window, "HeaderText")) >= 4.5, name + " header text");
            Check(badge.BorderThickness.Left > 0 && badge.CornerRadius.TopLeft > 0 &&
                Appearance.Contrast(background, edge) >= 3, name + " badge outline");
            if (contrast)
                Check(fill == background && edge == text && text == Token(window, "Ink"), name + " system colors");
            else
                Check(Appearance.Luminance(fill) < Appearance.Luminance(background) &&
                    Appearance.Contrast(fill, background) >= 1.2, name + " darker badge");
        }

        internal static async Task Run(Controller pacer, string directory, Action<Window,string> capture,
                                       System.Windows.Forms.ContextMenuStrip menu)
        {
            var window = pacer.Window;
            var appearance = pacer.Appearance;
            var catalog = ThemeCatalog.Load();
            var palette = (Button)window.FindName("OpenThemes");
            var showing = window.Dispatcher.InvokeAsync(() => palette.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            await Task.Delay(180);
            var picker = appearance.Picker;
            var cards = picker.Choices.Children.Cast<RadioButton>().ToArray();
            Check(cards.Length == catalog.Themes.Count + 1 && cards[0].IsChecked == true, "System Default");
            Check(((ItemsControl)cards[0].Template.FindName("Colors", cards[0])).Visibility == Visibility.Collapsed,
                "no custom swatches for system");
            Check(System.Windows.Automation.AutomationProperties.GetName(palette) == "Color themes", "palette button");
            int columns = picker.Choices.ColumnDefinitions.Count;
            Check(columns >= 1 && columns <= 3 && Grid.GetColumnSpan(cards[0]) == columns &&
                Grid.GetRow(cards[1 + columns]) == 2, "system row and custom grid");
            Action<Key, int> move = (key, index) =>
            {
                var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(picker.Window), 0, key)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                cards.Single(c => c.IsChecked == true).RaiseEvent(press);
                Check(press.Handled && cards[index].IsChecked == true && appearance.Active == cards[index].Tag,
                    "keyboard " + key);
            };
            move(Key.End, cards.Length - 1);
            move(Key.Home, 0);
            move(Key.Down, 1);
            move(Key.Down, 1 + columns);
            move(Key.Up, 1);
            move(Key.Right, 2);
            move(Key.Left, 1);
            move(Key.Up, 0);
            await Task.Delay(100);
            capture(picker.Window, "themes");
            if (!SystemParameters.HighContrast)
            {
                foreach (var card in cards.Skip(1))
                {
                    var theme = (Theme)card.Tag;
                    Click(card);
                    Check(appearance.Active == theme && card.IsChecked == true &&
                        cards.Count(x => x.IsChecked == true) == 1, "selection");
                    Check(new AppearanceChoice(directory).ThemeId == theme.Id, "persisted ID");
                    Check(Token(window, "Surface") == theme.Roles["appBackground"] &&
                        Token(picker.Window, "Card") == theme.Roles["surface"], "live resources");
                    CheckAppearanceButton(window, theme.Dark);
                    CheckBadge(window, theme.Name);
                    CompactTests.CheckTheme(window);
                    TrayIconTests.CheckTray(pacer, ((TextBlock)window.FindName("Left")).Text, "Daily Allowance");
                    PaceDashboardTests.CheckModeColors(window);
                    ((RadioButton)window.FindName("WeeklyMode")).IsChecked = true;
                    PaceDashboardTests.CheckModeColors(window);
                    ((RadioButton)window.FindName("DailyMode")).IsChecked = true;
                    card.ApplyTemplate();
                    var preview = (ItemsControl)card.Template.FindName("Colors", card);
                    Check(preview.Items.Cast<SolidColorBrush>().Select(b => b.Color).SequenceEqual(theme.Swatches) &&
                        ((TextBlock)card.Template.FindName("Description", card)).Text == theme.Description, "preview");
                    var miniature = (Viewbox)card.Content;
                    var mark = (FrameworkElement)card.Template.FindName("Check", card);
                    Check(miniature.IsVisible && !miniature.IsHitTestVisible && mark.IsVisible &&
                        ((TextBlock)picker.Window.FindName("Selection")).Text == theme.Name + " selected." &&
                        System.Windows.Automation.AutomationProperties.GetName(card) == theme.Name, "selected card");
                    foreach (var value in ThemeColors.Custom(theme))
                    {
                        Check(((SolidColorBrush)miniature.Resources[value.Key]).Color == value.Value, "local sample colors");
                        Check(theme.Swatches.Contains(Token(window, value.Key)), "palette-only colors");
                    }
                    Check(card.Template.Triggers.OfType<Trigger>().Any(t => t.Property == UIElement.IsMouseOverProperty &&
                        t.Setters.OfType<Setter>().Any(v => v.Property == TextBlock.TextDecorationsProperty)), "hover cue");
                    cards[0].IsEnabled = false;
                    var label = (TextBlock)cards[0].Template.FindName("Label", cards[0]);
                    Check(((SolidColorBrush)label.Foreground).Color == Token(window, "Disabled"), "disabled label");
                    cards[0].IsEnabled = true;
                    Check(Appearance.Contrast(Token(window, "MeterColor"), Token(window, "Track")) >= 3,
                        "meter contrast");
                    Check(Appearance.Contrast(Token(window, "OnGraphic"), Token(window, "Graphic")) >= 3,
                        "ring sign contrast");
                    appearance.Style(Colors.White, Colors.Black, Colors.Green, false, 1);
                    Check(Token(window, "Accent") == theme.Roles["primaryAction"], "Windows changes ignored");
                    appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1);
                    CheckBadge(window, theme.Name, true);
                    Check(!miniature.IsVisible && !preview.IsVisible && mark.IsVisible, "contrast hides decorative samples");
                    TrayIconTests.CheckTray(pacer, ((TextBlock)window.FindName("Left")).Text, "Daily Allowance");
                    Check(Token(window, "Ink") == Colors.White && appearance.Active == theme, "contrast override");
                    Check(Token(window, "OnGraphic") == Colors.Black && Token(window, "Graphic") == Colors.White,
                        "high contrast ring sign");
                    appearance.Apply();
                    CheckAppearanceButton(window, theme.Dark);
                    CheckBadge(window, theme.Name);
                    Check(Token(window, "Ink") == theme.Roles["primaryText"], "contrast recovery");
                    int index = Array.IndexOf(cards, card);
                    if (index <= 2 || index == 5 || index == 6)
                    {
                        await Task.Delay(140);
                        if (index <= 2) capture(picker.Window, "themes" + index);
                        capture(window, "custom" + index);
                    }
                }
                var selected = appearance.Active;
                var reopened = new Dashboard(new AppearanceChoice(directory));
                reopened.Window.Show();
                Check(reopened.Appearance.Active == selected &&
                    Token(reopened.Window, "Surface") == selected.Roles["appBackground"], "restored theme");
                reopened.Window.Close();
                var fallback = new Dashboard(new AppearanceChoice(directory), ThemeCatalog.Parse("{}"));
                fallback.Window.Show();
                Check(fallback.Appearance.Active == null &&
                    ((TextBlock)fallback.Window.FindName("AppearanceNotice")).Visibility == Visibility.Visible,
                    "missing collection");
                fallback.Window.Close();
                CaptureMenu(menu, "menu");
                appearance.Style(Colors.Black, Colors.White, Colors.Teal, false, 1.5);
                await Task.Delay(120);
                cards.Last().BringIntoView();
                await Task.Delay(180);
                capture(picker.Window, "themes-scaled");
                double previousWidth = picker.Window.Width;
                picker.Window.Width = 460;
                await Task.Delay(160);
                Check(picker.Choices.ColumnDefinitions.Count == 1 &&
                    cards.Last().ActualWidth <= picker.Choices.ActualWidth && cards.Last().IsChecked == true,
                    "narrow single column keeps selection");
                capture(picker.Window, "themes-narrow");
                picker.Window.Width = previousWidth;
            }
            Click(cards[0]);
            Check(appearance.Active == null && new AppearanceChoice(directory).ThemeId == null, "restore system");
            foreach (Color accent in new[] { Colors.Black, Colors.White, Colors.Gray, Colors.Teal,
                                             Colors.Yellow, Colors.RoyalBlue, Colors.HotPink, Colors.Lime })
            {
                appearance.Style(Colors.White, Colors.Black, accent, false, 1);
                CheckBadge(window, "Windows light " + accent);
                appearance.Style(Colors.Black, Colors.White, accent, false, 1);
                CheckBadge(window, "Windows dark " + accent);
            }
            appearance.Style(Colors.White, Colors.Black, Colors.Blue, true, 1);
            CheckBadge(window, "Windows light contrast", true);
            CaptureMenu(menu, "menu-contrast", true);
            appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            CaptureMenu(menu, "menu-light");
            Color light = Token(window, "Surface");
            appearance.Style(Colors.Black, Colors.White, Colors.Teal, false, 1);
            CaptureMenu(menu, "menu-dark", true);
            Check(light != Token(window, "Surface"), "Windows updates after restoration");
            ((Button)picker.Window.FindName("Done")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(appearance.Picker == null, "picker close");
            await showing;
            Check(palette.IsFocused, "Done returns focus");
            if (!SystemParameters.HighContrast)
            {
                appearance.Select(null);
                bool desktopDark = ((UIElement)window.FindName("MoonIcon")).IsVisible;
                foreach (var theme in catalog.Themes.GroupBy(t => t.Dark).Select(group => group.First()))
                {
                    var escape = window.Dispatcher.InvokeAsync(() =>
                    {
                        var modal = appearance.Picker;
                        Click(modal.Choices.Children.Cast<RadioButton>().Single(c => c.Tag != null && ((Theme)c.Tag).Id == theme.Id));
                        var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(modal.Window), 0, Key.Escape)
                            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                        modal.Window.RaiseEvent(key);
                    });
                    appearance.OpenThemes();
                    await escape;
                    Check(palette.IsFocused && appearance.Active.Id == theme.Id, "Escape preserves theme and returns focus");
                    CheckAppearanceButton(window, theme.Dark);
                    ((Button)window.FindName("SwitchAppearance")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    CheckAppearanceButton(window, !theme.Dark);
                    var saved = new AppearanceChoice(directory);
                    Check(saved.ThemeId == null && saved.Dark == (desktopDark != theme.Dark ? (bool?)null : !theme.Dark),
                        "toggle exits custom theme and follows desktop when possible");
                }
                appearance.Select(null);
            }
            var hiding = window.Dispatcher.InvokeAsync(window.Hide);
            appearance.OpenThemes();
            await hiding;
            Check(appearance.Picker == null, "hide with picker open");
            pacer.Show();
            Console.WriteLine("Checked " + cards.Length + " choices, persistence, fallback and live updates.");
        }

        internal static void CaptureMenu(System.Windows.Forms.ContextMenuStrip menu, string name, bool focusChoice = false)
        {
            string folder = Environment.GetEnvironmentVariable("PACER_TEST_IMAGES");
            if (string.IsNullOrEmpty(folder)) return;
            menu.Show(new System.Drawing.Point(30, 30));
            try
            {
                if (focusChoice) menu.Items["ShowPoints"].Select();
                else menu.Items[0].Select();
                using (var bitmap = new System.Drawing.Bitmap(menu.Width, menu.Height))
                {
                    menu.DrawToBitmap(bitmap, menu.ClientRectangle);
                    bitmap.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            finally { menu.Close(); }
        }
    }
}
