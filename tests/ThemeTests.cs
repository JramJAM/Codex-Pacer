// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using Json = System.Collections.Generic.Dictionary<string, object>;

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
            string help = AutomationProperties.GetHelpText(button);
            Check(button.IsEnabled && help.Contains("Right-click or Shift-click") &&
                ((string)button.ToolTip).Contains(help) &&
                AutomationProperties.GetName(button).StartsWith("App appearance: " + (dark ? "Dark" : "Light")) &&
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

        static void Press(Window window, UIElement item, Key key)
        {
            var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            item.RaiseEvent(press);
            Check(press.Handled, "keyboard " + key);
        }

        static ButtonBase Hit(Window window, FrameworkElement item)
        {
            var point = item.TranslatePoint(new Point(item.ActualWidth / 2, item.ActualHeight / 2), window);
            var hit = window.InputHitTest(point) as DependencyObject;
            while (hit != null && !(hit is ButtonBase)) hit = VisualTreeHelper.GetParent(hit);
            return hit as ButtonBase;
        }

        static AppearanceOverlay[] Overlays(Window window)
        {
            var root = (UIElement)window.Content;
            var layer = AdornerLayer.GetAdornerLayer(root);
            return (layer.GetAdorners(root) ?? new Adorner[0]).OfType<AppearanceOverlay>().ToArray();
        }

        internal static async Task FirstImport(Appearance appearance, string directory, Action<Window,string> capture)
        {
            var dispatcher = Application.Current.Dispatcher;
            var showing = dispatcher.InvokeAsync(appearance.OpenThemes);
            await Task.Delay(180);
            var picker = appearance.Picker;
            picker.Window.UpdateLayout();
            var defaults = appearance.Catalog.Themes.ToArray();
            var names = picker.Cards.Skip(1).Select(c => c.Current.Name).ToArray();
            Check(defaults.Length == 26 && picker.Cards.Count == 14 && appearance.Active == null &&
                picker.Cards[0].Option.IsChecked == true && !picker.Cards[0].Toggle.IsVisible &&
                names.SequenceEqual(names.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)) &&
                picker.Cards.Skip(1).All(c => c.Toggle.IsVisible && c.Toggle.Focusable &&
                    c.Current.Dark == appearance.Dark && c.Alternate.Dark != appearance.Dark), "fresh paired library");
            var first = picker.Cards[1];
            Check(Hit(picker.Window, first.Option) == first.Option && Hit(picker.Window, first.Toggle) == first.Toggle,
                "separate preview and apply targets");
            var original = first.Current;
            var other = first.Alternate;
            Action preview = () => first.Toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var live = Token(picker.Window.Owner, "Graphic");
            preview();
            appearance.Apply();
            picker.Window.UpdateLayout();
            if (!SystemParameters.HighContrast)
            {
                var sample = (StackPanel)((ContentPresenter)first.Root.FindName("Preview")).Content;
                var dashboard = (Viewbox)sample.Children[0];
                var ring = (System.Windows.Shapes.Path)dashboard.FindName("Ring");
                Check(((TextBlock)dashboard.FindName("StopPoint")).Text == "Stop at 52.8%" &&
                    ((SolidColorBrush)ring.Stroke).Color == other.Roles["graphicAccent"] &&
                    Token(picker.Window.Owner, "Graphic") == live, "preview recolors only the sample dashboard");
                capture(picker.Window, "picker-preview");
            }
            Check(Overlays(picker.Window).Length == 0, "card preview does not fade the window");
            Check(first.Current == other && appearance.Active == null && new AppearanceChoice(directory).ThemeId == null &&
                picker.Cards[0].Option.IsChecked == true && AutomationProperties.GetName(first.Toggle).Contains(original.Mode),
                "preview persists without applying");
            if (!SystemParameters.HighContrast)
            {
                Press(picker.Window, first.Option, Key.Enter);
                Check(first.Option.IsChecked == true && appearance.Active == other &&
                    picker.Cards.Skip(1).All(c => c.Current.Dark == other.Dark), "applied mode propagated");
                Check(Overlays(picker.Window.Owner).Any(o => o.Opacity == other.ScrimOpacity && !o.IsHitTestVisible) &&
                    Overlays(picker.Window).Length == (SystemParameters.ClientAreaAnimation ? 1 : 0),
                    "modal scrim and motion preference");
                for (int i = 0; i < 40 && Overlays(picker.Window).Length != 0; i++) await Task.Delay(50);
                Check(Overlays(picker.Window).Length == 0 && Overlays(picker.Window.Owner).Length == 1,
                    "fade completed without obscuring the UI");
                preview();
                Check(first.Option.IsChecked == false && new AppearanceChoice(directory).ThemeId == other.Key &&
                    ((TextBlock)picker.Window.FindName("Selection")).Text == other.Name + " (" + other.Mode + ") selected.",
                    "hidden active variant keeps selection without check");
                var toolbar = (Button)picker.Window.Owner.FindName("SwitchAppearance");
                Check(AutomationProperties.GetHelpText(toolbar).Contains(original.Name + " (" + original.Mode + ")"),
                    "partner in toolbar help");
                appearance.ChangeAppearance(false);
                Check(appearance.Active == original && new AppearanceChoice(directory).ThemeId == original.Key, "partner toggle");
                var reset = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right)
                    { RoutedEvent = UIElement.PreviewMouseRightButtonDownEvent };
                toolbar.RaiseEvent(reset);
                Check(reset.Handled && appearance.Active == null && !appearance.Manual.HasValue &&
                    new AppearanceChoice(directory).ThemeId == null, "right-click reset");
            }
            for (int i = 0; i < 40 && Overlays(picker.Window).Length != 0; i++) await Task.Delay(50);
            Check(Overlays(picker.Window).Length == 0, "rapid reset finished rendering");
            capture(picker.Window, "first-picker");
            var manage = (Button)picker.Window.FindName("Manage");
            var managing = dispatcher.InvokeAsync(() => manage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            await Task.Delay(160);
            var manager = picker.Manager;
            capture(manager.Window, "first-manager");
            var list = (StackPanel)manager.Window.FindName("List");
            var row = (FrameworkElement)list.Children[0];
            Check(list.Children.Count == 26 && row.ContextMenu.Items.Count == 3, "per-variant management and pair exports");
            var single = Path.Combine(directory, "variant.json");
            manager.Export(single, original, false, true);
            Check(ThemeCatalog.ReadImport(single).Themes.Single().Id == original.Id, "linked single export");
            ((Button)row.FindName("Request")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(((TextBlock)manager.Window.FindName("Prompt")).Text.Contains("JAM Themes.json"), "identify default owner");
            ((Button)manager.Window.FindName("Cancel")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var pair = Path.Combine(directory, "pair.json");
            manager.Export(pair, original, false);
            manager.Export(directory, original, true);
            Check(ThemeCatalog.ReadImport(pair).Themes.Count == 2 &&
                ThemeCatalog.ReadImport(Path.Combine(directory, original.Name + " Light.json")).Themes.Count == 1 &&
                ThemeCatalog.ReadImport(Path.Combine(directory, original.Name + " Dark.json")).Themes.Count == 1, "pair files");
            await manager.Import("tests/themes.json");
            await manager.Import("tests/themes.json");
            Check(appearance.Active == null && picker.Cards.Count == 20 && list.Children.Count == 32 &&
                ((TextBlock)manager.Window.FindName("Status")).Text.Contains("Skipped 6"), "import keeps system, skips IDs");
            var all = Path.Combine(directory, "all.json");
            manager.Export(all, null, false);
            Check(ThemeCatalog.ReadImport(all).Themes.Count == 32, "whole collection export");
            // A user pair can have different names and deliberately low-contrast colors.
            var variants = ((object[])((Json)ThemeJson.Parse(File.ReadAllText(pair)))["themes"]).Cast<Json>().ToArray();
            for (int i = 0; i < variants.Length; ++i)
            {
                variants[i]["id"] = "variant-" + i;
                variants[i]["pairedThemeId"] = "variant-" + (1 - i);
                variants[i]["name"] = i == 0 ? "alpha" : "Zulu";
                var swatches = (Json)variants[i]["swatches"];
                foreach (var key in swatches.Keys.ToArray()) swatches[key] = "#777777";
            }
            string custom = Path.Combine(directory, "user-pair.json");
            File.WriteAllText(custom, ThemeJson.Serialize(new Json { { "themes", variants } }));
            await manager.Import(custom);
            manager.Window.Close();
            await managing;
            var linked = picker.Cards.Single(c => c.Current != null && c.Current.Id.StartsWith("variant-"));
            int last = picker.Cards.Count - 1;
            Check(picker.Cards[appearance.Dark ? last : 1] == linked, "imported pair follows current mode");
            linked.Toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(picker.Cards[appearance.Dark ? 1 : last] == linked && appearance.Active == null,
                "preview reorders by displayed name without applying");
            if (!SystemParameters.HighContrast)
            {
                Press(picker.Window, linked.Option, Key.Enter);
                var paper = Token(picker.Window, "Surface");
                Check(paper == Color.FromRgb(119, 119, 119) && appearance.Active.Roles["primaryText"] == paper &&
                    Appearance.Contrast(Token(picker.Window, "Ink"), paper) >= 4.5 &&
                    Appearance.Contrast(Token(picker.Window, "Focus"), paper) >= 3,
                    "authored data untouched with legible text and focus");
                Press(picker.Window, linked.Option, Key.Home);
            }
            picker.Window.Close();
            await showing;
            // Exercise the remaining dashboard and manager checks on a library of unpaired imports.
            foreach (var variant in variants)
                Check(appearance.Catalog.Remove((string)variant["id"]) == null, "remove custom variants");
            foreach (var theme in defaults) Check(appearance.Catalog.Remove(theme.Id) == null, "remove bundled variant");
            Check(ThemeCatalog.Load(directory).Themes.Count == 6, "intentional removals survive restart");
            await CheckReload(appearance, directory);
            // Let the owner regain keyboard focus before exercising its settings popup.
            await dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        static async Task CheckReload(Appearance appearance, string directory)
        {
            var jam = Path.Combine(directory, "app", "assets", "JAM Themes.json");
            var personal = Path.Combine(directory, "User Themes.json");
            var userData = File.ReadAllText(personal);
            var active = appearance.Catalog.Find("sample-1");
            appearance.Select(active);
            File.Copy("assets/JAM Themes.json", jam, true);
            var dispatcher = Application.Current.Dispatcher;
            var opening = dispatcher.InvokeAsync(appearance.OpenThemes);
            await Task.Delay(220);
            var picker = appearance.Picker;
            var owner = picker.Window.Owner;
            var scroll = (ScrollViewer)owner.Content;
            double height = owner.ActualHeight;
            Check(picker.Cards.Count == 20 && appearance.Active.Id == active.Id &&
                picker.Cards.Single(c => c.Current == appearance.Active).Option.IsChecked == true,
                "reopen reads replaced defaults without changing personal selection");
            picker.Window.Close();
            await opening;

            File.Delete(jam);
            var doc = (Json)ThemeJson.Parse(userData);
            var item = ((object[])doc["themes"]).Cast<Json>().Single(t => (string)t["id"] == active.Id);
            item["name"] = "Edited";
            ((Json)item["swatches"])[(string)((Json)item["roles"])["graphicAccent"]] = "#123456";
            File.WriteAllText(personal, ThemeJson.Serialize(doc));
            opening = dispatcher.InvokeAsync(appearance.OpenThemes);
            await Task.Delay(220);
            picker = appearance.Picker;
            Check(picker.Cards.Count == 7 && appearance.Active.Name == "Edited" &&
                (SystemParameters.HighContrast || Token(picker.Window.Owner, "Graphic") == Color.FromRgb(18, 52, 86)),
                "reopen reloads current personal colors with no JAM file");
            picker.Window.Close();
            await opening;

            File.Delete(personal);
            opening = dispatcher.InvokeAsync(appearance.OpenThemes);
            await Task.Delay(220);
            picker = appearance.Picker;
            Check(picker.Cards.Count == 1 && picker.Cards[0].Option.IsChecked == true &&
                new AppearanceChoice(directory).ThemeId == null && !File.Exists(personal) && !File.Exists(jam),
                "missing files restore System Default without recreating collections");
            picker.Window.Close();
            await opening;
            File.WriteAllText(personal, userData);
            appearance.Catalog.Reload();
            appearance.Select(null);
            // The missing-selection notice changes the native minimum height. Wait
            // for both the frame and the scroll viewer to finish resizing.
            for (int i = 0; i < 40; i++)
            {
                await Task.Delay(50);
                if (Math.Abs(owner.ActualHeight - height) < 1 && scroll.ScrollableHeight < 1) break;
            }
        }

        internal static async Task Run(Controller pacer, string directory, Action<Window,string> capture,
                                       System.Windows.Forms.ContextMenuStrip menu)
        {
            var window = pacer.Window;
            var appearance = pacer.Appearance;
            var catalog = pacer.Appearance.Catalog;
            var palette = (Button)window.FindName("OpenThemes");
            var showing = window.Dispatcher.InvokeAsync(() => palette.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            await Task.Delay(180);
            var picker = appearance.Picker;
            var cards = picker.Cards.Select(c => c.Option).ToArray();
            Check(cards.Length == catalog.Themes.Count + 1 && cards[0].IsChecked == true, "System Default");
            Check(picker.Cards[0].Current == null && picker.Cards.All(c => !c.Toggle.IsVisible), "unpaired cards");
            Check(System.Windows.Automation.AutomationProperties.GetName(palette) == "Color themes", "palette button");
            int columns = picker.Choices.ColumnDefinitions.Count;
            Check(columns >= 1 && columns <= 3 && Grid.GetColumnSpan(picker.Cards[0].Root) == columns &&
                Grid.GetRow(picker.Cards[1 + columns].Root) == 2, "system row and custom grid");
            Action<Key, int> move = (key, index) =>
            {
                var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(picker.Window), 0, key)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                cards.Single(c => c.IsChecked == true).RaiseEvent(press);
                Check(press.Handled && cards[index].IsChecked == true && appearance.Active == picker.Cards[index].Current,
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
                    var entry = picker.Cards.Single(c => c.Option == card);
                    var theme = entry.Current;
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
                    picker.Window.UpdateLayout();
                    var sample = (StackPanel)((ContentPresenter)entry.Root.FindName("Preview")).Content;
                    var preview = (UniformGrid)sample.Children[1];
                    Check(preview.Children.Cast<Border>().Select(b => ((SolidColorBrush)b.Background).Color)
                        .SequenceEqual(theme.Swatches) &&
                        ((TextBlock)entry.Root.FindName("Description")).Text == theme.Description, "preview");
                    var miniature = (Viewbox)sample.Children[0];
                    var mark = (FrameworkElement)entry.Root.FindName("Check");
                    Check(miniature.IsVisible && !miniature.IsHitTestVisible && mark.IsVisible &&
                        ((TextBlock)picker.Window.FindName("Selection")).Text == theme.Name + " selected." &&
                        AutomationProperties.GetName(card) == theme.Name + ", " + theme.Mode, "selected card");
                    foreach (var value in ThemeColors.Custom(theme))
                        Check(((SolidColorBrush)miniature.Resources[value.Key]).Color == value.Value, "candidate dashboard colors");
                    Check(card.Template.Triggers.OfType<Trigger>().Any(t => t.Property == UIElement.IsMouseOverProperty),
                        "hover cue");
                    cards[0].IsEnabled = false;
                    var frame = (Border)cards[0].Template.FindName("Frame", cards[0]);
                    Check(((SolidColorBrush)frame.BorderBrush).Color == Token(window, "Disabled"), "disabled card");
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
                Check(reopened.Appearance.Active.Id == selected.Id &&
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
            await ManageThemes(picker, appearance, directory, capture);
            ((Button)picker.Window.FindName("Done")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(appearance.Picker == null, "picker close");
            await showing;
            Check(palette.IsFocused, "Done returns focus");
            if (!SystemParameters.HighContrast)
            {
                appearance.Select(null);
                foreach (var theme in catalog.Themes.GroupBy(t => t.Dark).Select(group => group.First()))
                {
                    var escape = window.Dispatcher.InvokeAsync(() =>
                    {
                        var modal = appearance.Picker;
                        Click(modal.Cards.Single(c => c.Current == theme).Option);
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
                    Check(saved.ThemeId == null && saved.Dark == !theme.Dark,
                        "unpaired toggle saves opposite manual mode");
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

        static async Task ManageThemes(ThemePicker picker, Appearance appearance, string directory,
            Action<Window,string> capture)
        {
            var manage = (Button)picker.Window.FindName("Manage");
            var done = (Button)picker.Window.FindName("Done");
            Action<Button> click = button => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            appearance.Select(picker.Cards[1].Current);
            picker.Window.UpdateLayout();
            Check(manage.IsVisible && manage.TranslatePoint(new Point(), done).X < 0, "manager beside Done");
            var showing = picker.Window.Dispatcher.InvokeAsync(() => click(manage));
            await Task.Delay(150);
            var manager = picker.Manager;
            var dialog = manager.Window;
            var list = (StackPanel)dialog.FindName("List");
            Action<int> request = index => click((Button)((FrameworkElement)list.Children[index]).FindName("Request"));
            int count = list.Children.Count;
            Check(count == appearance.Catalog.Themes.Count && dialog.IsVisible, "personal themes only");
            var single = Path.Combine(directory, "single.json");
            manager.Export(single, appearance.Active, false);
            Check(ThemeCatalog.ReadImport(single).Themes.Single().Id == appearance.Active.Id &&
                ((FrameworkElement)list.Children[0]).ContextMenu.Items.Count == 1, "unpaired export");
            capture(dialog, "manage");
            request(0);
            Check(((TextBlock)dialog.FindName("Prompt")).Text.Contains("User Themes.json"), "identify personal owner");
            click((Button)dialog.FindName("Cancel"));
            Check(appearance.Active != null && list.Children.Count == count, "cancel removal");
            request(1);
            click((Button)dialog.FindName("Remove"));
            Check(appearance.Active != null && list.Children.Count == count - 1 && Overlays(dialog).Length == 0,
                "remove inactive without fading");
            request(0);
            capture(dialog, "manage-confirm");
            click((Button)dialog.FindName("Remove"));
            Check(Overlays(dialog).Length == (!SystemParameters.HighContrast && SystemParameters.ClientAreaAnimation ? 1 : 0),
                "remove active fades back to System Default when motion is enabled");
            Check(appearance.Active == null && new AppearanceChoice(directory).ThemeId == null &&
                picker.Cards[0].Option.IsChecked == true, "remove active restores system");
            for (int remaining = count - 2; remaining > 0; --remaining)
            {
                request(0);
                click((Button)dialog.FindName("Remove"));
                Check(list.Children.Count == remaining - 1, "remove one theme at a time");
            }
            Check(picker.Choices.Children.Count == 1 && ThemeCatalog.Load(directory).Warning == null,
                "empty picker after restart");
            capture(dialog, "manage-empty");
            capture(picker.Window, "themes-empty");
            await manager.Import("README.md");
            Check(list.Children.Count == 0 && ((TextBlock)dialog.FindName("Status")).Text.Length > 0,
                "invalid import feedback");
            await manager.Import("tests/themes.json");
            Check(list.Children.Count == count && picker.Choices.Children.Count == count + 1 &&
                ThemeCatalog.Load(directory).Themes.Count == count, "live import and restart");
            appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            dialog.UpdateLayout();
            Check(((Button)dialog.FindName("Import")).IsVisible &&
                Token(dialog, "Ink") == Colors.White, "scaled contrast manager");
            capture(dialog, "manage-scaled");
            appearance.Apply();
            dialog.Close();
            await showing;
            Check(manage.IsFocused, "return focus to manager button");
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
