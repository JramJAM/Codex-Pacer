// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Pacer
{
    internal static class DashboardCornerTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Dashboard interaction failed: " + step);
        }

        static KeyEventArgs KeyEvent(Window window, Key key, RoutedEvent routed)
        {
            return new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, key)
                { RoutedEvent = routed };
        }

        static async Task CheckRecovery(Controller pacer)
        {
            var main = pacer.Window;
            var mini = (Button)main.FindName("MiniMode");
            var compact = (Button)main.FindName("CompactMode");
            Check(mini.ContextMenu == null && compact.ContextMenu == null, "no recovery before opening");
            foreach (bool small in new[] { true, false })
            {
                var close = small ? mini : compact;
                var other = small ? compact : mini;
                pacer.ToggleCompact(ModifierKeys.Shift, small);
                await Task.Delay(120);
                var card = pacer.IndependentWindow;
                var before = main.RestoreBounds;
                card.Left = -30000;
                card.Top = -30000;
                await Task.Delay(80);
                Check(card.PointToScreen(new Point()).X < -10000, "widget starts offscreen");
                Check(close.ContextMenu != null && other.ContextMenu == null, "only the close button");
                DashboardMouseTests.RightClick(close);
                var menu = close.ContextMenu;
                Check(menu.IsOpen && menu.Items.Count == 1, "right-click opens recovery");
                var action = (MenuItem)menu.Items[0];
                Check((string)action.Header == "Bring to Center", "recovery caption");
                var area = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
                action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                menu.IsOpen = false;
                await Task.Delay(120);
                var center = card.PointToScreen(new Point(card.ActualWidth / 2, card.ActualHeight / 2));
                Check(card == pacer.IndependentWindow && card.IsVisible && main.RestoreBounds == before &&
                    Math.Abs(center.X - area.Left - area.Width / 2.0) <= 1 &&
                    Math.Abs(center.Y - area.Top - area.Height / 2.0) <= 1, "recover existing widget " + center);
                close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(pacer.IndependentWindow == null && close.ContextMenu == null, "left click closes and removes menu");
            }
            Console.WriteLine("Right-click recovery of offscreen Mini and Compact passed.");
        }

        internal static async Task Run(Controller pacer)
        {
            pacer.Start(false);
            Window owner = pacer.Window;
            await Checks.Ready(owner);
            var client = (ScrollViewer)owner.Content;
            var corner = pacer.Corner;
            var center = new Point(6, 6);
            const MouseButton left = MouseButton.Left;
            const ModifierKeys shift = ModifierKeys.Shift;
            Func<bool> press = () => corner.Press(center, left, shift, true);
            Func<bool> release = () => corner.Release(center, left, shift, true);
            var focus = Keyboard.FocusedElement;
            foreach (var other in new[] { ModifierKeys.None, ModifierKeys.Control, shift | ModifierKeys.Control,
                shift | ModifierKeys.Alt, shift | ModifierKeys.Windows })
                Check(!corner.Press(center, left, other, true) && !release(), "modifiers");
            foreach (var outside in new[] { new Point(-.01, 6), new Point(6, -.01), new Point(8, 6), new Point(6, 8) })
            {
                Check(!corner.Press(outside, left, shift, true), "press outside");
                Check(press(), "press center");
                Check(!corner.Release(outside, left, shift, true), "release outside");
            }
            Check(!corner.Press(center, MouseButton.Right, shift, true) &&
                !corner.Press(center, left, shift, false), "other pointer");
            foreach (Action cancel in new Action[] {
                () => corner.Move(new Point(11, 6), shift, true),
                () => corner.Move(center, shift | ModifierKeys.Alt, true),
                () => corner.Move(center, shift, false),
                () => corner.Press(center, MouseButton.Middle, shift, false),
                () => client.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
                    { RoutedEvent = Mouse.LostMouseCaptureEvent }),
                () => owner.RaiseEvent(KeyEvent(owner, Key.LeftShift, Keyboard.PreviewKeyUpEvent)),
                () => owner.RaiseEvent(KeyEvent(owner, Key.LeftCtrl, Keyboard.PreviewKeyDownEvent)),
                () => owner.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, focus, null)
                    { RoutedEvent = Keyboard.LostKeyboardFocusEvent }) })
            {
                Check(press(), "capture");
                cancel();
                corner.Move(center, shift, true);
                Check(!release() && Mouse.Captured == null, "cancel and return");
            }
            Check(press() && !corner.Release(center, left, ModifierKeys.None, true), "release shift");
            Check(press() && !corner.Release(center, MouseButton.Right, shift, true), "release button");
            var start = new Point(0, 0);
            Check(corner.Press(start, left, shift, true), "drag start");
            corner.Move(new Point(2 + SystemParameters.MinimumHorizontalDragDistance, 2), shift, true);
            Check(!corner.Release(start, left, shift, true) && Keyboard.FocusedElement == focus, "drag and focus");

            foreach (string mode in new[] { "system", "sample-1", "sample-2" })
            {
                if (mode != "system") pacer.Appearance.Select(pacer.Appearance.Catalog.Find(mode));
                if (mode == "sample-2")
                    pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Blue, false, 1.5);
                await Task.Delay(120);
                var size = owner.RenderSize;
                var edge = new Point(7.99, 7.99);
                Check(client.InputHitTest(start) == owner.FindName("DashboardHeader") &&
                    client.InputHitTest(edge) == owner.FindName("DashboardHeader"), "blank header " + mode);
                var point = mode == "system" ? start : edge;
                Check(corner.Press(point, left, shift, true), "inside " + mode);
                var showing = owner.Dispatcher.InvokeAsync(() => corner.Release(point, left, shift, true));
                await Task.Delay(160);
                Check(owner.OwnedWindows.Count == 1 && !showing.Task.IsCompleted, "modal");
                var dialog = owner.OwnedWindows[0];
                Check(!press() && !release() && owner.OwnedWindows.Count == 1 && dialog.Owner == owner &&
                    dialog.WindowStartupLocation == WindowStartupLocation.CenterOwner &&
                    dialog.ResizeMode == ResizeMode.CanResize && dialog.MinWidth == 380 && dialog.MinHeight == 300 &&
                    dialog.Title.Contains(Program.Title), "owned resizable dialog");
                var text = (TextBox)dialog.FindName("LicenseText");
                Check(text.IsReadOnly && text.TextWrapping == TextWrapping.Wrap &&
                    text.Text == File.ReadAllText("LICENSE") && text.VerticalOffset == 0, "license fidelity");
                Check(text.Foreground == owner.FindResource("InputText") && text.Background == owner.FindResource("Input"),
                    "theme " + mode);
                if (mode == "sample-2")
                {
                    pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
                    Check(((SolidColorBrush)text.Foreground).Color == Colors.White &&
                        ((SolidColorBrush)text.Background).Color == Colors.Black, "live contrast override");
                }
                dialog.Width = 380;
                dialog.Height = 300;
                dialog.UpdateLayout();
                text.Focus();
                text.SelectAll();
                text.ScrollToEnd();
                dialog.UpdateLayout();
                Check(text.SelectedText == text.Text && text.VerticalOffset > 0, "selection and scrolling");
                if (mode == "system") ((Button)dialog.FindName("Dismiss")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else if (mode == "sample-1") text.RaiseEvent(KeyEvent(dialog, Key.Escape, Keyboard.PreviewKeyDownEvent));
                else dialog.Close();
                Check(await showing, "completed click");
                Check(owner.OwnedWindows.Count == 0 && owner.IsVisible && owner.RenderSize == size, "dismiss");
            }
            DashboardMouseTests.Run(owner);
            await CheckRecovery(pacer);
            ((Button)owner.FindName("CompactMode")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(((Button)owner.FindName("SwitchPacing")).IsVisible && !press(), "compact drag surface");
            Console.WriteLine("Dashboard pointer and modal checks passed.");
        }
    }
}
