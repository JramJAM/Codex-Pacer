using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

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

        static void Click(RadioButton card)
        {
            card.Focus();
            card.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
        }

        internal static async Task Run(Controller pacer, string directory, Action<Window,string> capture,
                                       System.Windows.Forms.ContextMenuStrip menu)
        {
            var window = pacer.Window;
            var appearance = pacer.Appearance;
            var catalog = ThemeCatalog.Load();
            var palette = (Button)window.FindName("OpenThemes");
            palette.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var picker = appearance.Picker;
            await Task.Delay(180);
            var cards = picker.Choices.Children.Cast<RadioButton>().ToArray();
            Check(cards.Length == catalog.Themes.Count + 1 && cards[0].IsChecked == true, "System Default");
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
                    foreach (var value in ThemeColors.Custom(theme))
                        Check(theme.Swatches.Contains(Token(window, value.Key)), "palette-only colors");
                    Check(Appearance.Contrast(Token(window, "MeterColor"), Token(window, "Track")) >= 3,
                        "meter contrast");
                    appearance.Style(Colors.White, Colors.Black, Colors.Green, false, 1);
                    Check(Token(window, "Accent") == theme.Roles["primaryAction"], "Windows changes ignored");
                    appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1);
                    Check(Token(window, "Ink") == Colors.White && appearance.Active == theme, "contrast override");
                    appearance.Apply();
                    Check(Token(window, "Ink") == theme.Roles["primaryText"], "contrast recovery");
                    if (card == cards[1] || card == cards[2])
                    {
                        await Task.Delay(140);
                        string suffix = card == cards[1] ? "1" : "2";
                        capture(picker.Window, "themes" + suffix);
                        capture(window, "custom" + suffix);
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
                CaptureMenu(menu);
                appearance.Style(Colors.Black, Colors.White, Colors.Teal, false, 1.5);
                await Task.Delay(120);
                cards.Last().BringIntoView();
                await Task.Delay(180);
                capture(picker.Window, "themes-scaled");
            }
            Click(cards[0]);
            Check(appearance.Active == null && new AppearanceChoice(directory).ThemeId == null, "restore system");
            appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            Color light = Token(window, "Surface");
            appearance.Style(Colors.Black, Colors.White, Colors.Teal, false, 1);
            Check(light != Token(window, "Surface"), "Windows updates after restoration");
            ((Button)picker.Window.FindName("Done")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(appearance.Picker == null, "picker close");
            appearance.OpenThemes();
            window.Hide();
            Check(appearance.Picker == null, "hide with picker open");
            pacer.Show();
            Console.WriteLine("Checked " + cards.Length + " choices, persistence, fallback and live updates.");
        }

        static void CaptureMenu(System.Windows.Forms.ContextMenuStrip menu)
        {
            string folder = Environment.GetEnvironmentVariable("PACER_TEST_IMAGES");
            if (string.IsNullOrEmpty(folder)) return;
            menu.Show(new System.Drawing.Point(30, 30));
            try
            {
                menu.Items[0].Select();
                using (var bitmap = new System.Drawing.Bitmap(menu.Width, menu.Height))
                {
                    menu.DrawToBitmap(bitmap, menu.ClientRectangle);
                    bitmap.Save(Path.Combine(folder, "menu.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            finally { menu.Close(); }
        }
    }
}
