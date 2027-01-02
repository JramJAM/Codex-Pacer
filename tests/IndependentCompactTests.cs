// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Pacer
{
    internal static class IndependentCompactTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Independent compact window failed at " + step);
        }

        static string Text(Window window, string name)
        {
            return ((TextBlock)window.FindName(name)).Text;
        }

        static void Invoke(Window window, string name)
        {
            ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static void CheckSurface(Window dashboard, Window card, bool locked)
        {
            CompactTests.CheckOpacity(card, 75, locked, dashboard);
            CompactTests.CheckOpacity(dashboard, null);
        }

        static async Task<Window> Open(Controller pacer)
        {
            Invoke(pacer.Window, "CompactMode");
            await Task.Delay(140);
            var card = pacer.IndependentWindow;
            var button = (Button)pacer.Window.FindName("CompactMode");
            Check(card != null && card != pacer.Window && card.IsVisible && card.WindowStyle == WindowStyle.None &&
                button.IsVisible && button.Content.ToString().Replace("_", "") == "Close Compact" &&
                new ButtonAutomationPeer(button).GetName() == "Close Compact Window", "Plain click opens alongside dashboard");
            RestartTests.CheckFixedDashboard(pacer.Window);
            CompactTests.CheckCardLayout(card);
            var scroll = (ScrollViewer)card.Content;
            var action = (Button)card.FindName("SwitchPacing");
            var bounds = action.TransformToAncestor(card).TransformBounds(new Rect(action.RenderSize));
            Check(scroll.ScrollableWidth < 1 && scroll.ScrollableHeight < 1 && action.IsVisible &&
                Math.Abs(bounds.Width - card.ActualWidth) < 1 &&
                Math.Abs(bounds.Height - card.ActualHeight) < 1, "independent controls fit the full card");
            return card;
        }

        static async Task CheckRefresh(Controller pacer, Window card, ManualResetEventSlim release)
        {
            var w = pacer.Window;
            var original = Text(card, "Left");
            card.Left += 12;
            card.Top += 8;
            await Task.Delay(80);
            var bounds = card.RestoreBounds;
            for (int i = 0; i < 2; i++)
            {
                Invoke(w, "Hide");
                Check(!w.IsVisible && card.IsVisible, "hide only the dashboard");
                if (i == 0)
                {
                    release.Reset();
                    try
                    {
                        Checks.Menu(pacer).Items[1].PerformClick();
                        Check(Text(card, "CompactStatus").StartsWith("Checking"), "refresh while dashboard hidden");
                    }
                    finally { release.Set(); }
                    await Checks.Ready(w);
                    Check(!w.IsVisible && Text(card, "CompactStatus").StartsWith("Updated") &&
                        Text(card, "Left") != original && Text(card, "Left") == Text(w, "Left") &&
                        Text(card, "CompactSummary").Contains("54%"), "live reading reaches both views");
                }
                Checks.Menu(pacer).Items[0].PerformClick();
                await Task.Delay(120);
                Check(w.IsVisible && pacer.IndependentWindow == card && card.IsVisible && card.RestoreBounds == bounds,
                    "tray restores dashboard without replacing or moving card");
            }
        }

        internal static async Task Run(Controller pacer, ManualResetEventSlim release, bool restart)
        {
            var w = pacer.Window;
            var button = (Button)w.FindName("CompactMode");
            pacer.Start(false);
            await Checks.Ready(w);
            await Task.Delay(150);
            Check(pacer.IndependentWindow == null && button.IsVisible &&
                button.Content.ToString().Replace("_", "") == "Compact", "dashboard alone at startup");
            if (restart) return;
            var name = new ButtonAutomationPeer(button).GetName();
            var label = button.Content;
            DashboardMouseTests.ShiftClick(button);
            await Task.Delay(140);
            Check(pacer.IndependentWindow == null && w.IsVisible && !button.IsVisible &&
                ((Button)w.FindName("SwitchPacing")).IsVisible, "Shift-click converts main window");
            Checks.Menu(pacer).Items[0].PerformClick();
            await Task.Delay(160);
            Check(button.IsVisible && pacer.IndependentWindow == null, "tray Open exits ordinary compact mode");

            var card = await Open(pacer);
            var previous = ((SolidColorBrush)card.FindResource("Card")).Color;
            Invoke(w, "SwitchAppearance");
            await Task.Delay(100);
            var current = ((SolidColorBrush)card.FindResource("Card")).Color;
            Check(current == ((SolidColorBrush)w.FindResource("Card")).Color &&
                (SystemParameters.HighContrast || previous != current), "live appearance follows dashboard");
            Invoke(card, "SwitchPacing");
            Check(((RadioButton)w.FindName("WeeklyMode")).IsChecked == true &&
                Text(card, "CompactSummary").Contains("Pace target"), "card switches dashboard to weekly");
            ((RadioButton)w.FindName("DailyMode")).IsChecked = true;
            Check(Text(card, "CompactSummary").Contains("55%") && Text(card, "Left") == Text(w, "Left"),
                "dashboard switches card to daily");
            var top = (MenuItem)w.FindName("AlwaysOnTop");
            top.IsChecked = true;
            SettingsTests.CheckTopmost(w, true);
            SettingsTests.CheckTopmost(card, true);
            top.IsChecked = false;
            SettingsTests.CheckTopmost(card, false);
            ((Slider)w.FindName("CompactOpacity")).Value = 75;
            await Task.Delay(320);
            CheckSurface(w, card, false);
            var locked = (MenuItem)w.FindName("LockCompact");
            locked.IsChecked = true;
            Check(!card.IsHitTestVisible && w.IsHitTestVisible && !((Button)card.FindName("ReturnDashboard")).IsVisible,
                "lock applies to independent card alone");
            SettingsTests.CheckTopmost(w, false);
            SettingsTests.CheckTopmost(card, true);
            CheckSurface(w, card, true);
            CompactLockTests.CheckHits(card, true);
            await CheckRefresh(pacer, card, release);
            var trayLock = Checks.Menu(pacer).Items["LockCompact"];
            trayLock.PerformClick();
            Check(!locked.IsChecked && card.IsHitTestVisible && ((Button)card.FindName("ReturnDashboard")).IsVisible,
                "tray unlock restores independent input in place");
            CheckSurface(w, card, false);
            CompactLockTests.CheckHits(card, false);
            trayLock.PerformClick();
            Invoke(w, "CompactMode");
            Check(!card.IsVisible && pacer.IndependentWindow == null && button.IsVisible && Equals(label, button.Content) &&
                new ButtonAutomationPeer(button).GetName() == name, "ordinary click closes locked card and restores command");
            Invoke(pacer.Window, "CompactMode");
            card = pacer.IndependentWindow;
            await Task.Delay(140);
            Check(card.IsVisible && !card.IsHitTestVisible && w.IsHitTestVisible, "open with lock already enabled");
            CheckSurface(w, card, true);
            Invoke(w, "Hide");
            pacer.Show();
            Check(w.IsVisible && pacer.IndependentWindow == card && card.IsVisible, "second launch retains locked card");
            Invoke(w, "CompactMode");
            locked.IsChecked = false;
            DashboardMouseTests.ShiftClick(button);
            Check(pacer.IndependentWindow == null && !button.IsVisible, "ordinary compact after independent close");
            TrayChoiceTests.RaiseClick(pacer, System.Windows.Forms.MouseButtons.Left, 2);
            await Task.Delay(160);
            Check(button.IsVisible, "double-click restores the ordinary dashboard");

            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1.5);
            await Task.Delay(180);
            var scroll = (ScrollViewer)w.Content;
            scroll.ScrollToBottom();
            w.UpdateLayout();
            var full = w.RestoreBounds;
            var refresh = (Button)w.FindName("Refresh");
            var origin = refresh.TranslatePoint(new Point(), w);
            card = await Open(pacer);
            RestartTests.CheckFooter(w, true);
            CheckSurface(w, card, false);
            Check(w.RestoreBounds == full && refresh.TranslatePoint(new Point(), w) == origin,
                "scaled dashboard and adjacent footer actions stay put");
            pacer.ToggleCompact(ModifierKeys.Shift);
            Check(!card.IsVisible && pacer.IndependentWindow == null && Equals(label, button.Content),
                "Shift-click closes instead of duplicating");

            card = await Open(pacer);
            Invoke(w, "Hide");
            Invoke(card, "ReturnDashboard");
            await Task.Delay(140);
            Check(!card.IsVisible && pacer.IndependentWindow == null && button.IsVisible, "arrow returns to hidden dashboard");
            card = await Open(pacer);
            Invoke(w, "Hide");
            card.Close();
            await Task.Delay(140);
            Check(pacer.IndependentWindow == null && button.IsVisible && Equals(label, button.Content),
                "window close clears independent state and restores dashboard");

            card = await Open(pacer);
            Console.WriteLine("Independent card, tray restore, live settings and native input checks passed.");
            bool closed = false;
            card.Closed += delegate { closed = true; };
            Application.Current.Exit += (sender, args) => {
                if (closed) return;
                Console.WriteLine("Independent compact window did not close on Quit.");
                args.ApplicationExitCode = 1;
            };
        }
    }
}
